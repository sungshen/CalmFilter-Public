from contextlib import redirect_stderr, redirect_stdout
import io
import json
import unittest
from unittest.mock import patch

import numpy as np

from fov import AnalysisError, load_settings
from fov.classify import FEATURE_NAMES, Classification, InsufficientRotation, classify, summarize
from fov.plugin import main as plugin_main
from fov.rotation import Estimate, fit


class ClassifierTests(unittest.TestCase):
    def test_boundaries(self):
        settings = load_settings(None)
        for angle, label in [(64.99, "매우 좁음"), (65, "좁음"), (80, "보통"),
                             (95, "넓음"), (110, "매우 넓음")]:
            with self.subTest(angle=angle):
                self.assertEqual(classify([Estimate(angle, 1)], settings), label)

    def test_equal_modes_are_ambiguous(self):
        with self.assertRaises(AnalysisError):
            classify([Estimate(72, 1), Estimate(102, 1)], load_settings(None))

    def test_detailed_result_uses_mode_and_fit_quality(self):
        estimates = [Estimate(87, .9), Estimate(88, .8), Estimate(102, .4)]
        result = summarize(estimates, load_settings(None))
        self.assertEqual((result.label, result.degrees), ("보통", 87))
        self.assertAlmostEqual(result.confidence, (1.7 / 2.1) * .85)

    def test_common_focal_length(self):
        width, height, degrees = 640, 360, 87
        focal = width / (2 * np.tan(np.deg2rad(degrees / 2)))
        center = np.array([(width - 1) / 2, (height - 1) / 2])
        x, y = np.meshgrid(np.linspace(80, 560, 12), np.linspace(60, 300, 8))
        source = np.column_stack((x.ravel(), y.ravel()))
        rays = np.column_stack((source - center, np.full(len(source), focal)))
        pairs = []
        for angle in (.025, -.035, .045, .055):
            c, s = np.cos(angle), np.sin(angle)
            rotation = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
            projected = rays @ rotation.T
            target = projected[:, :2] * focal / projected[:, 2:] + center
            pairs.append((source, target))
        estimate = fit((height, width), pairs)
        self.assertIsNotNone(estimate)
        self.assertAlmostEqual(estimate.degrees, degrees, delta=.25)
        estimate_features = summarize([estimate], load_settings(None)).features
        self.assertEqual(len(estimate_features), len(FEATURE_NAMES))
        self.assertTrue(np.isfinite(estimate_features).all())
        features = dict(zip(FEATURE_NAMES, estimate_features))
        self.assertEqual(features["baseline_hfov_degrees"], estimate.degrees)
        self.assertAlmostEqual(features["quadratic_flow_ratio"], np.tan(np.deg2rad(degrees / 2)) ** 2, delta=.1)
        self.assertIsNone(fit((height, width), [(source, source)] * 4))

        def distort(points, amount):
            original = (points[:, 0] - center[0]) / (width / 2)
            x = original.copy()
            for _ in range(6):
                x -= (x * (1 - amount + amount * x**2) - original) / (1 - amount + 3 * amount * x**2)
            distorted = points.copy()
            distorted[:, 0] = x * (width / 2) + center[0]
            return distorted

        for amount in (.04, -.04):
            with self.subTest(amount=amount):
                distorted_pairs = [(distort(before, amount), distort(after, amount)) for before, after in pairs]
                estimate = fit((height, width), distorted_pairs, probe_warp=True)
                self.assertIsNotNone(estimate)
                evidence = estimate.warp_evidence
                self.assertIsNotNone(evidence)
                self.assertGreater(amount * (evidence.gain - evidence.reverse_gain), 0.)



class PluginTests(unittest.TestCase):
    def run_plugin(self, **mock_args):
        output, errors = io.StringIO(), io.StringIO()
        with (patch("fov.plugin._analyze_result", **mock_args) as analyze,
              redirect_stdout(output), redirect_stderr(errors)):
            status = plugin_main(["video.mp4", "--config", "settings.json"])
        analyze.assert_called_once_with("video.mp4", config="settings.json")
        return status, output.getvalue(), errors.getvalue()

    def test_plugin_reports_a_classification(self):
        status, output, errors = self.run_plugin(return_value=Classification("보통", 87, .85))
        self.assertEqual(status, 0)
        self.assertFalse(errors)
        self.assertEqual(json.loads(output), {
            "status": "ok", "label": "보통", "score": 87,
            "modelVersion": "shared-rotation-v1", "confidence": .85,
        })

    def test_plugin_reports_an_expected_insufficient_result(self):
        status, output, errors = self.run_plugin(side_effect=InsufficientRotation("회전 구간 부족"))
        self.assertEqual(status, 0)
        self.assertFalse(errors)
        self.assertEqual(json.loads(output), {"status": "insufficient", "message": "회전 구간 부족"})

    def test_plugin_reports_other_errors_on_stderr(self):
        status, output, errors = self.run_plugin(side_effect=AnalysisError("파일 오류"))
        self.assertEqual(status, 1)
        self.assertFalse(output)
        self.assertIn("파일 오류", errors)


if __name__ == "__main__":
    unittest.main()
