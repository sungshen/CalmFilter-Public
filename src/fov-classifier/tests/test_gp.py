import io
import json
import tempfile
import unittest
from dataclasses import replace
from contextlib import redirect_stdout
from pathlib import Path
from unittest.mock import patch

import numpy as np

from fov import load_settings
from fov.classify import Classification, FEATURE_NAMES
from fov.gp import HORIZONTAL_WARP_CALIBRATION, fit, load
from fov.gp_workflow import MODEL_VERSION, Observation, correct, evaluate, train
from fov.plugin import main as plugin_main
from fov.rotation import WarpEvidence


def features(angle):
    return (angle,) + (0.,) * (len(FEATURE_NAMES) - 1)


class GpTests(unittest.TestCase):
    def test_round_trip_and_out_of_range_prediction(self):
        rows = [features(angle) for angle in (70, 80, 90)]
        model = fit(rows, [-3., -3., -3.])
        mean, spread = model.predict(features(80))
        self.assertLess(mean, -2)
        self.assertGreater(spread, 0)
        with tempfile.TemporaryDirectory() as directory:
            model_path = Path(directory) / "gp.npz"
            model.save(model_path)
            np.testing.assert_allclose(load(model_path).predict(features(80)), (mean, spread))
        self.assertLess(abs(model.predict(features(500))[0]), .01)

    def test_uncertainty_falls_back_without_changing_geometry_confidence(self):
        class Predictor:
            result = (-4., 2.)

            def predict(self, _):
                return self.result

        model = Predictor()
        baseline = Classification("넓음", 96., .83, features(96))
        settings = load_settings(None)
        corrected, spread = correct(baseline, model, settings)
        self.assertEqual((corrected.label, corrected.degrees, corrected.confidence, spread),
                         ("보통", 92., .83, 2.))
        model.result = (-4., 6.)
        self.assertEqual(correct(baseline, model, settings), (baseline, None))

    def test_plugin_outputs_corrected_degrees_and_uncertainty(self):
        baseline = Classification("넓음", 96., .83, features(96))
        output = io.StringIO()
        with (patch("fov.gp.load") as load_model,
              patch("fov.plugin._analyze_result", return_value=baseline), redirect_stdout(output)):
            load_model.return_value.predict.return_value = (-4., 2.)
            self.assertEqual(plugin_main(["clip.mp4", "--gp-model", "fov-model.npz"]), 0)
        self.assertEqual(json.loads(output.getvalue()), {
            "status": "ok", "label": "보통", "score": 92., "confidence": .83,
            "modelVersion": MODEL_VERSION, "uncertaintyDegrees": 2.,
        })

    def test_selective_model_requires_warp_evidence_and_independent_agreement(self):
        class Predictor:
            calibration = HORIZONTAL_WARP_CALIBRATION
            result = (5., 1.)

            def predict(self, _):
                return self.result

        model = Predictor()
        baseline = Classification("보통", 87., .8, features(87))
        settings = load_settings(None)
        matched = replace(baseline, warp_evidence=WarpEvidence(.3, -.1, 4.))
        result, uncertainty = correct(matched, model, settings)
        self.assertEqual((result.degrees, uncertainty, result.confidence), (92., 1., .8))
        for evidence in (None, WarpEvidence(.02, -.1, 4.), WarpEvidence(.15, .13, 4.),
                         WarpEvidence(.3, .4, 4.), WarpEvidence(.3, -.1, -4.)):
            with self.subTest(evidence=evidence):
                candidate = replace(baseline, warp_evidence=evidence)
                self.assertEqual(correct(candidate, model, settings), (candidate, None))
        for prediction in ((5., 3.), (-5., 1.), (12., 1.)):
            with self.subTest(prediction=prediction):
                model.result = prediction
                self.assertEqual(correct(matched, model, settings), (matched, None))

    def test_warp_training_excludes_other_conditions_and_persists_gate(self):
        baseline = Classification("보통", 87., .8, features(87))
        rows = [
            Observation(game, 92., baseline, condition="cubic_warp")
            for game in ("A", "B")
        ]
        rows.append(Observation("A", 87., baseline, condition="wobble"))
        model = train(rows, horizontal_warp=True)
        np.testing.assert_array_equal(model.residuals, [5., 5.])
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "gp.npz"
            model.save(path)
            self.assertEqual(load(path).calibration, HORIZONTAL_WARP_CALIBRATION)
        with self.assertRaisesRegex(ValueError, "systematic underestimation"):
            train([replace(row, expected=87.) for row in rows], horizontal_warp=True)

    def test_plugin_probes_warp_before_using_selective_model(self):
        baseline = Classification("보통", 87., .8, features(87))
        output = io.StringIO()
        with (patch("fov.gp.load") as load_model,
              patch("fov.plugin._analyze_result", return_value=baseline) as analyze,
              redirect_stdout(output)):
            load_model.return_value.calibration = HORIZONTAL_WARP_CALIBRATION
            self.assertEqual(plugin_main(["clip.mp4", "--gp-model", "warp.npz"]), 0)
        analyze.assert_called_once_with("clip.mp4", config=None, probe_warp=True)
        load_model.return_value.predict.assert_not_called()
        self.assertEqual(json.loads(output.getvalue()), {
            "status": "ok", "label": "보통", "score": 87., "confidence": .8,
            "modelVersion": "shared-rotation-v1",
        })

    def test_evaluation_excludes_held_out_game_and_tracks_movement(self):
        settings = load_settings(None)
        baseline = Classification("보통", 87., .8, features(87))
        rows = [Observation(game, 85., baseline) for game in ("A", "A", "B", "B")]
        rows.extend([Observation("A", None, baseline), Observation("B", None, None)])
        with (patch("fov.gp_workflow.train") as train,
              patch("fov.gp_workflow.correct", return_value=(baseline, None))):
            result = evaluate(rows, settings)
        self.assertEqual([set(row.game for row in args.args[0]) for args in train.call_args_list],
                         [{"B"}, {"A"}])
        self.assertEqual(result["movement_false_acceptance_rate"], .5)


if __name__ == "__main__":
    unittest.main()
