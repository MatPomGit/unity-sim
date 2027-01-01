"""Verify or encode sealed Studio PNG sequences without changing their source files."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import struct
import subprocess
import tempfile
import uuid


def digest(data):
    return hashlib.sha256(data).hexdigest()


def file_digest(path):
    checksum = hashlib.sha256()
    with path.open('rb') as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b''):
            checksum.update(chunk)
    return checksum.hexdigest()


def local_path(path, root):
    """Reject traversal, symlinks and Windows junctions inside the render tree."""
    path = Path(os.path.abspath(path))
    relative = path.relative_to(root)
    cursor = root
    for part in ('', *relative.parts):
        cursor = cursor / part
        info = cursor.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, 'st_file_attributes', 0) & 0x400:
            raise ValueError(f'Linked render path: {cursor}')
    return path


def read_receipt(path, root, *, for_video=True):
    path = local_path(path, root)
    if path.name != 'receipt.json' or not path.is_file():
        raise ValueError('Expected receipt.json inside renders/.')
    raw = path.read_bytes()
    receipt = json.loads(raw)
    if not isinstance(receipt, dict) or any(type(receipt.get(k)) is not int for k in ('schema', 'frames', 'width', 'height', 'fps')):
        raise ValueError('Invalid receipt fields.')
    frames, width, height, fps = (receipt[k] for k in ('frames', 'width', 'height', 'fps'))
    files = receipt.get('files')
    if (receipt['schema'] != 1 or frames < 1 or not isinstance(files, list) or len(files) != frames
            or not 1 <= fps <= 120 or min(width, height) < 1
            or not isinstance(receipt.get('fingerprint'), str) or not receipt['fingerprint']):
        raise ValueError('Invalid render receipt.')
    if for_video and (frames < 2 or min(width, height) < 2 or width % 2 or height % 2):
        raise ValueError('Invalid video receipt; photos and odd dimensions cannot be encoded.')
    expected = [f'frame_{i:04d}.png' for i in range(frames)]
    if sorted(p.name for p in path.parent.iterdir() if p.suffix.lower() == '.png') != sorted(expected):
        raise ValueError('Unexpected or missing PNG frames.')
    for name, frame in zip(expected, files):
        if (not isinstance(frame, dict) or frame.get('name') != name
                or type(frame.get('bytes')) is not int or frame['bytes'] <= 0
                or not isinstance(frame.get('sha256'), str) or len(frame['sha256']) != 64
                or any(c not in '0123456789abcdef' for c in frame['sha256'])):
            raise ValueError(f'Invalid frame metadata: {name}')
        if not local_path(path.parent / name, root).is_file():
            raise ValueError(f'Not a regular frame: {name}')
    return path, digest(raw), receipt


def frame_bytes(path, frame, root, dimensions):
    # The bytes verified here are the exact bytes fed to FFmpeg, not a second read.
    data = local_path(path.parent / frame['name'], root).read_bytes()
    if len(data) != frame['bytes'] or digest(data) != frame['sha256']:
        raise ValueError(f'Frame integrity check failed: {frame["name"]}')
    if (len(data) < 33 or data[:16] != b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR'
            or struct.unpack('>II', data[16:24]) != dimensions):
        raise ValueError(f'Invalid PNG size: {frame["name"]}')
    return data


def verify_receipts(receipt_paths, root):
    """Check sealed frame bytes and dimensions without decoding or writing files."""
    root = Path(os.path.abspath(root))
    results = []
    for path in receipt_paths:
        try:
            path, receipt_hash, receipt = read_receipt(path, root, for_video=False)
            dimensions = (receipt['width'], receipt['height'])
            for frame in receipt['files']:
                frame_bytes(path, frame, root, dimensions)
        except (OSError, ValueError, TypeError) as error:
            raise ValueError(f'{path}: {error}') from error
        results.append({
            'receipt': path.relative_to(root).as_posix(),
            'receipt_sha256': receipt_hash,
            'fingerprint': receipt['fingerprint'],
            'frames': receipt['frames'],
            'width': dimensions[0],
            'height': dimensions[1],
            'fps': receipt['fps'],
        })
    if not results:
        raise ValueError('Supply at least one receipt.')
    # Check every receipt again after all frame snapshots have been read.
    for result in results:
        path = local_path(root / result['receipt'], root)
        if file_digest(path) != result['receipt_sha256']:
            raise ValueError(f'Receipt changed during verification: {path}')
    return results


def encode(receipt_paths, root, ffmpeg):
    root = Path(os.path.abspath(root))
    clips = [read_receipt(p, root) for p in receipt_paths]
    if not clips:
        raise ValueError('Supply at least one receipt.')
    width, height, fps = (clips[0][2][k] for k in ('width', 'height', 'fps'))
    if any((r['width'], r['height'], r['fps']) != (width, height, fps) for _, _, r in clips):
        raise ValueError('All clips must have the same resolution and frame rate.')
    total = sum(r['frames'] for _, _, r in clips)
    montage = len(clips) > 1
    target_dir = root / ('montage-' + uuid.uuid4().hex) if montage else clips[0][0].parent
    target = target_dir / 'film.mp4'
    if os.path.lexists(target):
        raise FileExistsError(f'Output already exists: {target}')
    # Temporary files on the same volume; no render directories or PNG files overwritten.
    with tempfile.TemporaryDirectory(prefix='.encode-', dir=root if montage else target_dir) as work:
        temporary = Path(work) / 'film.mp4'
        command = [str(ffmpeg), '-nostdin', '-n', '-loglevel', 'error', '-xerror', '-progress', 'pipe:1',
                   '-f', 'image2pipe', '-framerate', str(fps), '-vcodec', 'png', '-i', 'pipe:0',
                   '-an', '-c:v', 'libx264', '-preset', 'slow', '-crf', '18', '-pix_fmt', 'yuv420p',
                   '-fps_mode', 'passthrough', '-movflags', '+faststart', str(temporary)]
        with tempfile.TemporaryFile() as progress:
            with subprocess.Popen(command, stdin=subprocess.PIPE, stdout=progress) as process:
                try:
                    for path, _, receipt in clips:
                        for frame in receipt['files']:
                            process.stdin.write(frame_bytes(path, frame, root, (width, height)))
                    process.stdin.close()
                    if process.wait() != 0:
                        raise ValueError('FFmpeg failed. PNG originals remain unchanged.')
                except BaseException:
                    process.kill()
                    raise
            progress.seek(0)
            fields = dict(line.split('=', 1) for line in progress.read().decode().splitlines() if '=' in line)
        if fields.get('progress') != 'end' or int(fields.get('frame', '0')) != total or not temporary.is_file() or temporary.stat().st_size == 0:
            raise ValueError('FFmpeg did not produce the expected frame count.')
        # Refuse publication if the receipt changed while its frame snapshot was encoded.
        for path, expected_hash, _ in clips:
            if file_digest(local_path(path, root)) != expected_hash:
                raise ValueError(f'Receipt changed during encoding: {path.name}')
        if montage:
            manifest = {'schema': 1, 'frames': total, 'width': width, 'height': height, 'fps': fps,
                        'clips': [{'receipt': p.relative_to(root).as_posix(), 'sha256': h, 'frames': r['frames']}
                                  for p, h, r in clips], 'film_sha256': file_digest(temporary)}
            # The exclusive directory belongs to this attempt only.
            target_dir.mkdir()
            try:
                (target_dir / 'montage.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
                os.rename(temporary, target)
            except BaseException:
                shutil.rmtree(target_dir)
                raise
        elif os.name == 'nt':
            os.rename(temporary, target)  # Windows rename rejects existing destinations.
        else:
            os.link(temporary, target)  # Atomic no-overwrite publication on POSIX.
    return target


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, required=True)
    action = parser.add_mutually_exclusive_group(required=True)
    action.add_argument('--ffmpeg', type=Path)
    action.add_argument('--verify-only', action='store_true')
    parser.add_argument('receipts', nargs='+', type=Path)
    args = parser.parse_args()
    try:
        if args.verify_only:
            print(json.dumps(verify_receipts(args.receipts, args.root), indent=2))
        else:
            print(f'Encoded: {encode(args.receipts, args.root, args.ffmpeg)}')
    except (OSError, ValueError, TypeError, subprocess.SubprocessError) as error:
        parser.exit(1, f'{error}\n')


if __name__ == '__main__':
    main()
