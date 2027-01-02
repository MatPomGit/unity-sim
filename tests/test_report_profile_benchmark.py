import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from scripts.report_profile_benchmark import MODES, summarize


class ProfileBenchmarkTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name) / 'queue'
        self.root.mkdir()
        self.paths = {}
        for i, mode in enumerate(MODES, 1):
            self.paths[mode] = self.make_attempt(mode, i * 1200)

    def make_attempt(self, mode, capture, suffix='a'):
        folder = self.root / f'benchmark-{mode.lower()}' / f'fingerprint-{mode}' / f'attempt-{suffix}'
        folder.mkdir(parents=True)
        receipt = {'schema': 1, 'fingerprint': f'fingerprint-{mode}', 'frames': 120,
                   'width': 1920, 'height': 1080, 'fps': 30, 'files': [{} for _ in range(120)]}
        raw = json.dumps(receipt).encode()
        (folder / 'receipt.json').write_bytes(raw)
        timing = {**{k: receipt[k] for k in ('schema', 'fingerprint', 'frames', 'width', 'height', 'fps')},
                  'mode': mode, 'shotId': f'benchmark-{mode.lower()}', 'sceneGuid': 'scene',
                  'sceneHash': 'scene-hash', 'profilesHash': 'profiles-hash', 'environmentHash': 'env-hash', 'unityVersion': '6000.7.1f1',
                  'graphicsDevice': 'Synthetic device', 'graphicsApi': 'Direct3D11', 'graphicsDriver': 'test',
                  'operatingSystem': 'Windows fixture', 'processor': 'CPU fixture', 'graphicsMemoryCapacityMB': 16384,
                  'warmupFrames': 30, 'warmupMilliseconds': 100, 'recorderSetupMilliseconds': 50,
                  'captureMilliseconds': capture, 'receiptSha256': hashlib.sha256(raw).hexdigest()}
        path = folder / 'timing.json'
        path.write_text(json.dumps(timing), encoding='utf-8')
        return path

    def change(self, mode, **fields):
        path = self.paths[mode]
        data = json.loads(path.read_text())
        data.update(fields)
        path.write_text(json.dumps(data), encoding='utf-8')

    def test_comparison_and_cli_are_read_only(self):
        before = {p: p.read_bytes() for p in self.root.rglob('*') if p.is_file()}
        result = summarize(self.root)
        self.assertEqual([p['mode'] for p in result['profiles']], list(MODES))
        self.assertEqual([p['capture_time_vs_draft'] for p in result['profiles']], [1, 2, 3, 4])
        self.assertEqual(result['profiles'][0]['mean_capture_wall_ms_per_frame'], 10)
        self.assertEqual(result['profiles'][0]['effective_capture_fps'], 100)
        script = Path(__file__).resolve().parents[1] / 'scripts/report_profile_benchmark.py'
        run = subprocess.run([sys.executable, str(script), str(self.root)], check=True, capture_output=True, text=True)
        self.assertEqual(json.loads(run.stdout), result)
        self.assertEqual({p: p.read_bytes() for p in self.root.rglob('*') if p.is_file()}, before)

    def test_missing_and_duplicate_modes(self):
        self.paths['Photo'].unlink()
        with self.assertRaisesRegex(ValueError, 'Missing profiles: Photo'):
            summarize(self.root)
        self.make_attempt('Draft', 1200, 'duplicate')
        with self.assertRaisesRegex(ValueError, 'Multiple attempts'):
            summarize(self.root)

    def test_receipt_must_be_sealed_and_unchanged(self):
        receipt = self.paths['Film'].with_name('receipt.json')
        receipt.write_bytes(receipt.read_bytes() + b' ')
        with self.assertRaisesRegex(ValueError, 'Receipt hash mismatch'):
            summarize(self.root)
        receipt.unlink()
        with self.assertRaisesRegex(ValueError, 'Missing sealed receipt'):
            summarize(self.root)

    def test_incomparable_scene_profile_or_hardware(self):
        for key in ('sceneHash', 'profilesHash', 'environmentHash', 'graphicsDriver'):
            with self.subTest(key=key):
                data = self.paths['Film'].read_bytes()
                self.change('Film', **{key: 'different'})
                with self.assertRaisesRegex(ValueError, f'Incomparable Film: {key}'):
                    summarize(self.root)
                self.paths['Film'].write_bytes(data)

    def test_reject_invalid_timing_and_receipt_metadata(self):
        for invalid in (0, -1, float('nan'), float('inf'), True):
            with self.subTest(invalid=invalid):
                self.change('Film', captureMilliseconds=invalid)
                with self.assertRaisesRegex(ValueError, 'captureMilliseconds|positive time'):
                    summarize(self.root)
        self.change('Film', captureMilliseconds=1, fps=60)
        with self.assertRaisesRegex(ValueError, 'Receipt fps mismatch'):
            summarize(self.root)


if __name__ == '__main__':
    unittest.main()
