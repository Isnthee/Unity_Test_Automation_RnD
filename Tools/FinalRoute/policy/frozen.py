"""Frozen CPU policy for a single full-route Unity play session.

Only the tracker produces route features. It has no authority over the game,
the test verdict, or key selection. The GRU chooses all eight keys.
"""
from __future__ import annotations

import hashlib
import io
import math
import re
from dataclasses import dataclass
from pathlib import Path

import numpy as np
import torch
from torch import nn

SHA256 = "1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516"
WIDE = 132
ANIM = 17
ACTOR = 400 + WIDE + ANIM
ROUTE = 40
LEN = 40 + ACTOR + 16 + 8 + 12
SHARP = 1.5
DEFAULT_BOXES = Path(__file__).resolve().parents[3] / "Assets/FinalRoute/Boundaries.cs"


class Net(nn.Module):
    """Same operation order and names as the Go model, for batch size one."""

    def __init__(self):
        super().__init__()
        self.terrain = nn.Sequential(
            nn.Conv2d(3, 16, 3, 1, 1), nn.SiLU(), nn.Conv2d(16, 24, 3, 2, 1),
            nn.SiLU(), nn.Flatten(), nn.Linear(24 * 5 * 7, 96), nn.SiLU(),
        )
        self.wide = nn.Sequential(nn.Linear(WIDE, 64), nn.SiLU())
        self.entity = nn.Sequential(nn.Linear(8, 48), nn.SiLU(), nn.Linear(48, 48), nn.SiLU())
        self.me = nn.Sequential(nn.Linear(32 + 6 + ANIM + ROUTE, 128), nn.SiLU())
        self.mix = nn.Sequential(nn.Linear(96 + 64 + 48 + 128, 256), nn.SiLU())
        self.memory = nn.GRU(256, 256)
        self.policy = nn.Linear(256, 8)
        self.value = nn.Linear(256, 1)
        self.persistence = nn.Parameter(torch.ones(8))

    def forward(self, x, route, hidden):
        cells = x[:, 160:277]
        solid = cells.clamp(max=1.) * (cells < 2)
        special = (cells == 2.).float() - (cells == 2.5).float()
        grid = torch.stack((solid, special, x[:, 277:394]), 1).reshape(-1, 3, 9, 13)
        objects = x[:, 32:160].reshape(-1, 16, 8)
        entities = (self.entity(objects) * (objects[:, :, :1] > 0).float()).max(1).values
        player = self.me(torch.cat((x[:, :32], x[:, 394:400], x[:, 400 + WIDE:], route), 1))
        inp = self.mix(torch.cat((self.terrain(grid), self.wide(x[:, 400:400 + WIDE]), entities, player), 1))
        out, hidden = self.memory(inp.unsqueeze(0), hidden)
        logits = self.policy(out) + self.persistence * (2 * x[None, :, 20:28] - 1)
        return logits[0], hidden


def load(model_path):
    """Verify exactly the bytes deserialized, with no fallback to another version."""
    raw = Path(model_path).read_bytes()
    if hashlib.sha256(raw).hexdigest() != SHA256:
        raise ValueError("Final route policy SHA-256 mismatch")
    checkpoint = torch.load(io.BytesIO(raw), map_location="cpu", weights_only=True)
    if checkpoint["update"] != 9034 or checkpoint["sharp"] != SHARP or not checkpoint["foes"]:
        raise ValueError("Unknown policy feature contract")
    torch.set_num_threads(1)
    net = Net()
    net.load_state_dict(checkpoint["net"], strict=True)
    net.requires_grad_(False)
    return net.eval()


@dataclass(frozen=True)
class Node:
    stage: int
    point: int
    visit: int
    box: tuple
    check: bool


# Auxiliary landmarks are only observation features, never success conditions.
EXTRA = {
    (2, 0): [(20.5, 3.3, 3., 1.5), (31.5, 2.3, 3., 1.5), (41., 2.3, 1.8, 1.5), (54.5, 2.3, 1.3, 1.5)],
    (3, 4): [(92.2, 11.7, .9, 1.3)],
}


def _inside(box, x, y):
    return abs(x - box[0]) <= box[2] and abs(y - box[1]) <= box[3]


def _gap(box, x, y, weight):
    return math.hypot(max(0., abs(x - box[0]) - box[2]), weight * max(0., abs(y - box[1]) - box[3]))


def _home(s):
    """Is the first platform back at its starting position?"""
    x, y = float(s[3]), float(s[4])
    for q in range(72, 200, 8):
        if (abs(float(s[q]) * 14 - 9) < .4 and abs(x + float(s[q + 1]) * 14 + 4.88) < .6
                and abs(y + float(s[q + 2]) * 10 + 21.21) < .6):
            return True
    return False


class Tracker:
    """Advance a private observation cursor, including after ordinary in-game respawns."""

    def __init__(self, boundaries_path):
        text = Path(boundaries_path).read_text(encoding="utf-8-sig")
        text = re.sub(r"//[^\n]*", "", text)
        rows = re.findall(r"new\s+Vector4\s*\[\s*\]\s*\{([^{}]+)\}", text)
        if len(rows) != 16:
            raise ValueError("Expected 16 stages in Boundaries.cs")
        self.nodes = []
        self.first, self.check = {}, {}
        self.low = []
        for stage, row in enumerate(rows):
            if stage in (0, 1, 2, 6, 7, 15):
                self.low.append(len(self.nodes))
            visit = len(self.low) - 1
            points = re.findall(r"new\s+Vector4\s*\(([^)]*)\)", row)
            if not points:
                raise ValueError(f"Missing boundaries for stage {stage}")
            for k, point in enumerate(points):
                box = tuple(float(v.strip().rstrip("fF")) for v in point.split(","))
                if len(box) != 4 or not all(math.isfinite(v) for v in box):
                    raise ValueError(f"Invalid boundary {stage}.{k}")
                self.first[stage, k] = len(self.nodes)
                for b in EXTRA.get((stage, k), ()):
                    self.nodes.append(Node(stage, k, visit, b, False))
                self.check[stage, k] = len(self.nodes)
                self.nodes.append(Node(stage, k, visit, box, True))
        self.ride = self.check[10, 2]
        self.down = self.check[11, 3]
        self.pad = self.check[12, 0]
        self.pending = self.again = False
        self.apart = self.debt = 0
        self.items = 0
        self.prev = None
        self.e = 0
        self.moved = 0

    def _nearest(self, x, y, limit, respawn):
        lo = self.low[self.nodes[limit].visit]
        weight = 2. if respawn else 3.
        best = None
        if respawn:
            for j in range(limit, lo - 1, -1):
                if _gap(self.nodes[j].box, x, y, weight) <= 6.:
                    best = j
                    break
        if best is None:
            best = min(range(lo, limit + 1), key=lambda j: _gap(self.nodes[j].box, x, y, weight))
        if best < limit and _inside(self.nodes[best].box, x, y):
            best += 1
        return best

    def _fallen(self, y):
        if self.e <= self.low[self.nodes[self.e].visit]:
            return False
        a, b = self.nodes[self.e - 1].box, self.nodes[self.e].box
        return y < min(a[1] - a[3], b[1] - b[3]) - 4.

    def _advance(self, s, first, limit, good):
        tick, x, y = int(s[1]), float(s[3]), float(s[4])
        here = good and self.nodes[self.e].visit == int(s[36])
        if self.pending and here:
            self.pending = self.again = False
            self.e = self._nearest(x, y, limit, True)
        elif here and s[37] == 1 and self.e <= limit and self._fallen(y):
            self.e = self._nearest(x, y, self.e, False)
            self.again = False
        if here and self.e < limit:
            visit = self.nodes[self.e].visit
            for j in range(min(self.e + 3, limit - 1), self.e, -1):
                if self.nodes[j].visit == visit and _inside(self.nodes[j].box, x, y):
                    self.e = j
                    break
        while self.e < limit and here and _inside(self.nodes[self.e].box, x, y):
            self.e += 1
            self.moved = tick
        if self.e == self.ride and self.e < first:
            if not self.again and _home(s):
                self.again, self.moved = True, tick
            if not self.again:
                self.e += 1
        elif self.e >= first or not self.ride <= self.e <= self.ride + 3:
            self.again = False
        box = self.nodes[self.pad].box
        if self.e == self.pad and self.e < first and here and s[37] == 1 and x > box[0] + box[2] + .3:
            self.e += 1
            self.moved = tick

    def observe(self, s):
        a = self.prev
        stage = int(s[7]), int(s[8])
        tick = int(s[1])
        if a is None:
            self.e = self.first[stage]
            self.moved = tick
        else:
            old = int(a[7]), int(a[8])
            gap = int(s[14] + s[15] - s[16])
            # Two overlapping respawns can produce only one return of control.
            if s[17] and s[5] > 0 and not s[18] and gap != self.debt:
                self.apart += 1
                if self.apart >= 3:
                    self.debt, self.apart = gap, 0
            else:
                self.apart = 0
        good = bool(s[17] and s[5] > 0 and not s[18] and s[14] + s[15] == s[16] + self.debt)
        if a is not None:
            same = s[36] == a[36] and s[2] == a[2]
            near = abs(float(s[3] - a[3])) < 2 and abs(float(s[4] - a[4])) < 3
            live = same and near and self.good and good and s[16] == a[16]
            crossing = (s[18] and same and near and a[5] > 0 and s[5] > 0 and s[16] == a[16]
                        and a[16] + self.debt == a[14] + a[15] and s[16] + self.debt == s[14] + s[15])
            if stage != old:
                self.e = len(self.nodes) if stage[0] >= 16 else self.first[stage]
                self.moved = tick
            if s[14] > a[14] or s[15] > a[15]:
                self.pending = True
            if stage[0] < 16:
                self._advance(s, self.first[stage], self.check[stage], good)
            if live and (s[38] > a[38] or s[39] > a[39]):
                self.moved = tick
            if same and good and not s[-17]:
                if ((stage[0] == old[0] and s[-36:-32].sum() > a[-36:-32].sum())
                        or s[-28] > a[-28] or s[-27] > a[-27]):
                    self.moved = tick
            if (int(s[6]) & ~self.items) and (live or crossing):
                self.moved = tick
        self.items |= int(s[6])
        self.prev, self.good = s.copy(), good
        return self._features(s, stage)

    def _features(self, s, stage):
        f = np.zeros(ROUTE, np.float32)
        f[24] = np.clip((s[-5] - s[1]) / 3000, 0, 2)
        f[25] = s[36] / 5
        if self.e >= len(self.nodes) or stage[0] >= 16:
            f[16] = 1
            return f
        e = self.e
        while e > 0 and self.nodes[e].visit > int(s[36]):
            e -= 1
        n = self.nodes[e]
        back = e < self.first[stage]
        redo = self.again and self.ride <= e <= self.ride + 3
        down = back and e in (self.down, self.down + 1)
        if redo or down:
            back = False
        f[n.stage] = 1
        f[17] = n.point / 8
        dx, dy = n.box[0] - float(s[3]), n.box[1] - float(s[4])
        f[18] = np.clip(dx / 12, -3, 3)
        f[19] = np.clip(dy / 12, -3, 3)
        f[20] = np.clip(dx / 2, -1, 1)
        f[21] = np.clip(dy / 2, -1, 1)
        f[22] = n.box[2] / 3
        f[23] = n.box[3] / 3
        # Match the learned observation convention for retraversed platforms.
        f[26:31] = 1 if back else s[-36:-31]
        if redo:
            f[26:31] = 0
            f[26:29] = (e > self.ride, e > self.ride + 1, e > self.ride + 2)
        if down:
            f[26:31] = (1, 0, 0, 0, 1)
        if e + 1 < len(self.nodes) and self.nodes[e + 1].visit == n.visit:
            b = self.nodes[e + 1].box
            f[31] = np.clip((b[0] - float(s[3])) / 12, -3, 3)
            f[32] = np.clip((b[1] - float(s[4])) / 12, -3, 3)
            f[33] = 1
        f[36] = float(back)
        f[37] = min(1., max(0., float(s[1] - self.moved) / 1500))
        f[38] = float(n.check)
        if s[-25] > 0:
            f[34] = np.clip(s[-24] / 12, -3, 3)
            f[35] = np.clip(s[-23] / 6, -2, 2)
            f[39] = min(1., float(s[-25]) / 8)
        return f


class Session:
    """Per-playthrough GRU, cursor and random stream, independent of worker order."""

    def __init__(self, net, seed, boundaries_path=None):
        self.net = net
        self.tracker = Tracker(boundaries_path or DEFAULT_BOXES)
        self.hidden = torch.zeros(1, 1, 256)
        self.rng = torch.Generator(device="cpu").manual_seed(int(seed))
        with torch.inference_mode():
            for _ in range(3):
                logits, _ = net(torch.zeros(1, ACTOR), torch.zeros(1, ROUTE), self.hidden)
                self._sample(logits)

    def _sample(self, logits):
        bits = torch.bernoulli((logits * SHARP).sigmoid(), generator=self.rng)
        return int(np.packbits(bits.numpy().astype(np.uint8), axis=1, bitorder="little")[0, 0])

    @torch.inference_mode()
    def act(self, s):
        s = np.asarray(s, dtype=np.float32)
        if s.shape != (LEN,) or not np.isfinite(s).all() or s[9]:
            raise ValueError("Expected one finite, nonterminal Go observation")
        route = self.tracker.observe(s)
        actor = torch.from_numpy(s[40:40 + ACTOR].copy()).unsqueeze(0)
        logits, self.hidden = self.net(actor, torch.from_numpy(route[None, :]), self.hidden)
        return self._sample(logits)
