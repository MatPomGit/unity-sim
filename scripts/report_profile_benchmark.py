"""Compare four sealed Studio Recorder timing reports, without modifying renders."""

import argparse
import hashlib
import json
import math
from pathlib import Path


MODES = ('Draft', 'LookDev', 'Film', 'Photo')
TEXT_CONFIG = ('sceneGuid', 'sceneHash', 'profilesHash', 'environmentHash', 'unityVersion', 'graphicsDevice',
          'graphicsApi', 'graphicsDriver', 'operatingSystem', 'processor')
INT_CONFIG = ('graphicsMemoryCapacityMB', 'frames', 'width', 'height', 'fps', 'warmupFrames')
CONFIG = TEXT_CONFIG + INT_CONFIG
TIMES = ('warmupMilliseconds', 'recorderSetupMilliseconds', 'captureMilliseconds')


def load_timing(path):
    if path.is_symlink() or not path.is_file():
        raise ValueError(f'Invalid timing report: {path}')
    data = json.loads(path.read_text(encoding='utf-8'))
    if not isinstance(data, dict) or type(data.get('schema')) is not int or data['schema'] != 1:
        raise ValueError(f'Unsupported timing schema: {path}')
    mode = data.get('mode')
    if mode not in MODES or data.get('shotId') != f'benchmark-{mode.lower()}':
        raise ValueError(f'Not a profile benchmark shot: {path}')
    for key in TEXT_CONFIG + ('fingerprint',):
        if not isinstance(data.get(key), str) or not data[key]:
            raise ValueError(f'Missing {key}: {path}')
    for key in INT_CONFIG:
        minimum = 0 if key in ('graphicsMemoryCapacityMB', 'warmupFrames') else 1
        if type(data.get(key)) is not int or data[key] < minimum:
            raise ValueError(f'Invalid {key}: {path}')
    for key in TIMES:
        value = data.get(key)
        if type(value) not in (int, float) or not math.isfinite(value) or value < 0:
            raise ValueError(f'Invalid {key}: {path}')
    if data['captureMilliseconds'] <= 0:
        raise ValueError(f'Capture must take positive time: {path}')

    receipt_path = path.with_name('receipt.json')
    if receipt_path.is_symlink() or not receipt_path.is_file():
        raise ValueError(f'Missing sealed receipt: {path}')
    raw = receipt_path.read_bytes()
    if hashlib.sha256(raw).hexdigest() != data.get('receiptSha256'):
        raise ValueError(f'Receipt hash mismatch: {path}')
    receipt = json.loads(raw)
    if not isinstance(receipt, dict) or type(receipt.get('schema')) is not int or receipt['schema'] != 1:
        raise ValueError(f'Unsupported receipt schema: {path}')
    for key in ('fingerprint', 'frames', 'width', 'height', 'fps'):
        if type(receipt.get(key)) is not type(data[key]) or receipt[key] != data[key]:
            raise ValueError(f'Receipt {key} mismatch: {path}')
    if not isinstance(receipt.get('files'), list) or len(receipt['files']) != data['frames']:
        raise ValueError(f'Receipt frame count mismatch: {path}')
    return data


def summarize(queue_dir):
    queue_dir = Path(queue_dir)
    if not queue_dir.is_dir():
        raise ValueError(f'Queue directory not found: {queue_dir}')
    by_mode = {}
    for path in sorted(queue_dir.rglob('timing.json')):
        data = load_timing(path)
        mode = data['mode']
        if mode in by_mode:
            raise ValueError(f'Multiple attempts for {mode}; use one fresh benchmark queue.')
        by_mode[mode] = (path, data)
    if set(by_mode) != set(MODES):
        raise ValueError(f'Missing profiles: {", ".join(m for m in MODES if m not in by_mode)}')
    baseline = by_mode['Draft'][1]
    config = {k: baseline[k] for k in CONFIG}
    results = []
    for mode in MODES:
        path, data = by_mode[mode]
        changed = [key for key in CONFIG if data[key] != config[key]]
        if changed:
            raise ValueError(f'Incomparable {mode}: {", ".join(changed)}')
        capture = data['captureMilliseconds']
        results.append({
            'mode': mode, 'timing': path.relative_to(queue_dir).as_posix(),
            'fingerprint': data['fingerprint'], 'receipt_sha256': data['receiptSha256'],
            'warmup_wall_ms': data['warmupMilliseconds'],
            'recorder_setup_wall_ms': data['recorderSetupMilliseconds'],
            'capture_wall_ms': capture,
            'mean_capture_wall_ms_per_frame': capture / data['frames'],
            'effective_capture_fps': 1000 * data['frames'] / capture,
            'capture_time_vs_draft': capture / baseline['captureMilliseconds'],
        })
    return {'schema': 1, 'measurement': 'Recorder wall time (not GPU frame time)', 'configuration': config,
            'profiles': results}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('queue_dir', type=Path, help='One fresh profile benchmark queue directory in renders/')
    args = parser.parse_args()
    try:
        print(json.dumps(summarize(args.queue_dir), indent=2, allow_nan=False))
    except (OSError, ValueError, TypeError, OverflowError) as error:
        parser.exit(1, f'{error}\n')


if __name__ == '__main__':
    main()
