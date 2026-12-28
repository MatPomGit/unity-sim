import hashlib
import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zlib

from scripts.encode_video import encode, read_receipt, frame_bytes, file_digest


def png(rgb, width=8, height=8):
    def chunk(name, body):
        data = name + body
        return struct.pack('>I', len(body)) + data + struct.pack('>I', zlib.crc32(data))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 2, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress((b'\0' + bytes(rgb) * width) * height)) + chunk(b'IEND', b''))


class EncodeTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name) / 'renders'
        self.root.mkdir()
        self.a = self.clip('a', (255, 0, 0))
        self.b = self.clip('b with spaces', (0, 0, 255))

    def clip(self, name, color, fps=24, width=8, height=8):
        folder = self.root / name
        folder.mkdir()
        files = []
        for i in range(2):
            data = png(color, width, height)
            path = folder / f'frame_{i:04d}.png'
            path.write_bytes(data)
            files.append({'name': path.name, 'bytes': len(data), 'sha256': hashlib.sha256(data).hexdigest()})
        receipt = folder / 'receipt.json'
        receipt.write_text(json.dumps({'schema': 1, 'frames': 2, 'width': width, 'height': height, 'fps': fps,
                                       'fingerprint': name, 'files': files}))
        return receipt

    def test_file_digest_without_python311_api(self):
        path = self.root / 'digest.bin'
        with patch.dict(hashlib.__dict__):
            hashlib.__dict__.pop('file_digest', None)
            for data in (b'', bytes(range(256)) * 8193):
                with self.subTest(length=len(data)):
                    path.write_bytes(data)
                    self.assertEqual(file_digest(path), hashlib.sha256(data).hexdigest())

    @unittest.skipUnless(shutil.which('ffmpeg'), 'local FFmpeg unavailable')
    def test_encode_without_python311_api(self):
        originals = {p: p.read_bytes() for p in self.root.rglob('*') if p.is_file()}
        with patch.dict(hashlib.__dict__):
            hashlib.__dict__.pop('file_digest', None)
            single = encode([self.a], self.root, shutil.which('ffmpeg'))
            montage = encode([self.b, self.a], self.root, shutil.which('ffmpeg'))
        self.assertTrue(single.is_file())
        manifest = json.loads((montage.parent / 'montage.json').read_text())
        self.assertEqual(manifest['film_sha256'], hashlib.sha256(montage.read_bytes()).hexdigest())
        for path, data in originals.items():
            self.assertEqual(path.read_bytes(), data)
        self.assertFalse(list(self.root.rglob('.encode-*')))

    def test_validate_receipt_and_reject_extra_png(self):
        self.assertEqual(read_receipt(self.a, self.root)[2]['frames'], 2)
        (self.a.parent / 'extra.png').write_bytes(png((1, 2, 3)))
        with self.assertRaisesRegex(ValueError, 'Unexpected'):
            read_receipt(self.a, self.root)

    def test_reject_outside_and_linked_source(self):
        outside = Path(self.temp.name) / 'receipt.json'
        outside.write_bytes(self.a.read_bytes())
        with self.assertRaises(ValueError):
            read_receipt(outside, self.root)
        link = self.root / 'linked'
        try:
            link.symlink_to(self.a.parent, target_is_directory=True)
        except OSError:
            return  # Windows may prohibit symlink creation without developer mode.
        with self.assertRaisesRegex(ValueError, 'Linked'):
            read_receipt(link / 'receipt.json', self.root)

    def test_mixed_formats_and_invalid_receipt_are_rejected_before_launch(self):
        other = self.clip('other', (0, 255, 0), fps=30)
        with self.assertRaisesRegex(ValueError, 'same resolution'):
            encode([self.a, other], self.root, 'not-an-executable')
        self.assertFalse(list(self.root.glob('montage-*')))
        data = json.loads(self.a.read_text())
        data['files'][0]['name'] = '../other.png'
        self.a.write_text(json.dumps(data))
        with self.assertRaisesRegex(ValueError, 'Invalid frame metadata'):
            encode([self.a], self.root, 'not-an-executable')

    def test_existing_film_is_preserved(self):
        target = self.a.parent / 'film.mp4'
        target.write_bytes(b'old film')
        with self.assertRaises(FileExistsError):
            encode([self.a], self.root, 'not-an-executable')
        self.assertEqual(target.read_bytes(), b'old film')

    @unittest.skipUnless(shutil.which('ffmpeg') and shutil.which('ffprobe'), 'local FFmpeg suite unavailable')
    def test_actual_montage_order_and_integrity(self):
        originals = {p: p.read_bytes() for p in self.root.rglob('*') if p.is_file()}
        target = encode([self.b, self.a], self.root, shutil.which('ffmpeg'))
        info = json.loads(subprocess.check_output(['ffprobe', '-v', 'error', '-show_streams', '-of', 'json', str(target)]))['streams'][0]
        self.assertEqual((info['width'], info['height'], info['r_frame_rate'], info['nb_frames']), (8, 8, '24/1', '4'))
        raw = subprocess.check_output(['ffmpeg', '-v', 'error', '-i', str(target), '-pix_fmt', 'rgb24', '-f', 'rawvideo', '-'])
        self.assertEqual(len(raw), 4 * 8 * 8 * 3)
        for index in range(4):
            red, _, blue = raw[index * 8 * 8 * 3:index * 8 * 8 * 3 + 3]
            self.assertGreater(blue if index < 2 else red, 200)
        manifest = json.loads((target.parent / 'montage.json').read_text())
        self.assertEqual([x['receipt'] for x in manifest['clips']], ['b with spaces/receipt.json', 'a/receipt.json'])
        self.assertEqual(manifest['film_sha256'], hashlib.sha256(target.read_bytes()).hexdigest())
        for path, data in originals.items():
            self.assertEqual(path.read_bytes(), data)
        single = encode([self.a], self.root, shutil.which('ffmpeg'))
        self.assertEqual(single, self.a.parent / 'film.mp4')
        self.assertTrue(single.is_file())

    @unittest.skipUnless(shutil.which('ffmpeg') and shutil.which('ffprobe'), 'local FFmpeg suite unavailable')
    def test_cli_montage_1080p_with_space_in_path(self):
        a = self.clip('review A', (255, 0, 0), fps=30, width=1920, height=1080)
        b = self.clip('review B', (0, 0, 255), fps=30, width=1920, height=1080)
        script = Path(__file__).resolve().parents[1] / 'scripts' / 'encode_video.py'
        result = subprocess.run([sys.executable, str(script), '--root', str(self.root),
                                 '--ffmpeg', 'ffmpeg', '--', str(b), str(a)],
                                check=True, capture_output=True, text=True)
        target, = self.root.glob('montage-*/film.mp4')
        self.assertIn(str(target), result.stdout)
        info = json.loads(subprocess.check_output(['ffprobe', '-v', 'error', '-show_streams', '-of', 'json',
                                                   str(target)]))['streams'][0]
        self.assertEqual((info['width'], info['height'], info['r_frame_rate'], info['nb_frames']),
                         (1920, 1080, '30/1', '4'))
        manifest = json.loads((target.parent / 'montage.json').read_text())
        self.assertEqual([x['receipt'] for x in manifest['clips']], ['review B/receipt.json', 'review A/receipt.json'])
        self.assertEqual(manifest['film_sha256'], hashlib.sha256(target.read_bytes()).hexdigest())

    @unittest.skipUnless(shutil.which('ffmpeg'), 'local FFmpeg unavailable')
    def test_changed_receipt_during_encoding_is_not_published(self):
        def modify_receipt(path, frame, root, dimensions):
            data = frame_bytes(path, frame, root, dimensions)
            if path == self.b and frame['name'] == 'frame_0001.png':
                path.write_bytes(path.read_bytes() + b' ')
            return data
        with patch('scripts.encode_video.frame_bytes', side_effect=modify_receipt):
            with self.assertRaisesRegex(ValueError, 'Receipt changed'):
                encode([self.a, self.b], self.root, shutil.which('ffmpeg'))
        self.assertFalse(list(self.root.glob('montage-*')))
        self.assertFalse(list(self.root.glob('.encode-*')))

    @unittest.skipUnless(shutil.which('ffmpeg'), 'local FFmpeg unavailable')
    def test_tampered_frame_leaves_no_film(self):
        (self.b.parent / 'frame_0001.png').write_bytes(png((0, 255, 0)))
        with self.assertRaisesRegex(ValueError, 'integrity check failed'):
            encode([self.a, self.b], self.root, shutil.which('ffmpeg'))
        self.assertFalse(list(self.root.glob('montage-*')))
        self.assertFalse(list(self.root.glob('.encode-*')))


if __name__ == '__main__':
    unittest.main()
