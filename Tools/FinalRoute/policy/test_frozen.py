"""Offline inference checks. Run from the checkout with .venv/Scripts/python.exe -B Tools/FinalRoute/policy/test_frozen.py."""

from pathlib import Path
import unittest

import numpy as np
import torch

import frozen


MODEL = Path(__file__).resolve().parents[3] / "ReinforcementLearning/Final/best-9034.pt"


def initial_state():
    s = np.zeros(frozen.LEN, dtype=np.float32)
    s[1], s[2], s[5], s[17], s[19], s[-5] = 2, 1, 5, 1, 4 / 3, 30000
    return s


class Contract(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.net = frozen.load(MODEL)

    def test_unknown_model_rejected_before_loading(self):
        with self.assertRaisesRegex(ValueError, "SHA-256"):
            frozen.load(__file__)

    def test_unusable_observation(self):
        player = frozen.Session(self.net, 1234)
        for column, value in ((9, 1), (100, np.nan), (200, np.inf)):
            s = initial_state()
            s[column] = value
            with self.assertRaises(ValueError):
                player.act(s)
        with self.assertRaises(ValueError):
            player.act(initial_state()[:-1])
        self.assertIsNone(player.tracker.prev)

    def test_route_reference(self):
        tracker = frozen.Tracker(frozen.DEFAULT_BOXES)
        self.assertEqual(len(tracker.nodes), 81)
        self.assertEqual(len(tracker.check), 76)
        self.assertEqual(tracker.first[2, 0] + 4, tracker.check[2, 0])
        self.assertEqual(tracker.first[3, 4] + 1, tracker.check[3, 4])
        s = initial_state()
        before = s.copy()
        r = tracker.observe(s)
        np.testing.assert_array_equal(s, before)
        # Reference output from the original v9034 policy on this synthetic packet.
        logits, _ = self.net(torch.zeros(1, 549), torch.from_numpy(r[None]), torch.zeros(1, 1, 256))
        np.testing.assert_allclose(
            logits.numpy()[0],
            [-16.460445, 6.286530, -.706483, -5.609441, 1.804669, -.915464, -4.878574, -3.245350],
            atol=2e-5,
        )

    def test_independent_seeded_draws(self):
        first = frozen.Session(self.net, 38840746)
        second = frozen.Session(self.net, 38840746)
        noise = frozen.Session(self.net, 3822)
        observed = []
        for step in range(16):
            s = initial_state()
            s[0], s[1] = step, 2 + step * 4
            observed.append(first.act(s))
            noise.act(s)
            torch.rand(17)
            self.assertEqual(observed[-1], second.act(s))
            self.assertTrue(torch.equal(first.hidden, second.hidden))
        # PyTorch 2.11 CPU, same three warm-up draws as the standalone player.
        if torch.__version__.split("+")[0] == "2.11.0":
            self.assertEqual(observed, [50, 18, 2, 2, 2, 2, 34, 0, 2, 2, 32, 34, 34, 2, 34, 34])


if __name__ == "__main__":
    unittest.main()
