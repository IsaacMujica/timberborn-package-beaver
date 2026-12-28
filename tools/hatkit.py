"""Small modelling kit for beaver hats: turned shapes, tubes, leaves and rivets with soft shading and corner colours,
written as .timbermesh with the names of stock materials. No game file is used or copied.

Hat space, in head sizes: x to the beaver's right, y forward, z up. The crown of the head is an ellipse of 1 x 1 at z = 0
(where a hat band sits) and its top is at z = TOP. fit() turns that into the space of the #Head bone."""
import math
import random
import struct
import zlib

import numpy as np

TAU = 2 * math.pi
TOP = .62           # how high the head goes above the band, in head sizes

# role: (stock material, how the picture is laid on it, patch u0 v0 u1 v1, pictures per head size)
SKINS = {
    'cloth': ('Plaster_White', 'patch', (.2, .1, .4, .4), .10),
    'metal': ('BaseMetal', 'patch', (.03, .54, .47, .97), .16),
    'wood': ('BaseWood_White', 'wood', (.0, .045, .046, .452), .30),
    'dark': ('BaseWood_Brown', 'wood', (.0, .045, .046, .452), .30),
}
IRON_TEETH = {'BaseWood_White': 'BaseWood_Grey', 'BaseWood_Brown': 'BaseWood_DarkBrown'}


def v(*p): return np.array(p, float)
def unit(a): return a / max(np.linalg.norm(a), 1e-12)


def colour(text):
    return np.array([int(text[i:i + 2], 16) / 255 for i in (1, 3, 5)])


def shade(c, k): return np.clip(np.asarray(c) * k, 0, 1)


class Hat:
    def __init__(self, faction, seed=1):
        self.faction, self.it = faction, faction == 'IronTeeth'
        self.rnd = random.Random(seed)
        self.faces = []      # points, role, colour per corner, smoothing group
        self.group = 0

    # ---- one face
    def face(self, pts, role, col, out=None):
        """out: a direction the face must look to. The game draws only the front of a face."""
        pts = np.array(pts, float)
        keep = [k for k in range(len(pts)) if np.linalg.norm(pts[k] - pts[k - 1]) > 1e-6]
        pts = pts[keep]
        if len(pts) < 3: return
        col = colour(col) if isinstance(col, str) else np.asarray(col, float)
        col = np.broadcast_to(col, (len(keep) and max(len(keep), 1), 3)).copy() if col.ndim == 1 else col[keep]
        n = np.cross(pts[1] - pts[0], pts[2] - pts[0])
        if len(pts) == 4: n = n + np.cross(pts[2] - pts[0], pts[3] - pts[0])
        if np.linalg.norm(n) < 1e-10: return
        if out is not None and n @ np.array(out, float) < 0: pts, col = pts[::-1], col[::-1]
        self.faces.append((pts, role, col, self.group))

    def new(self): self.group += 1

    def grid(self, rows, role, col, closed=True, facing=1, lining=None):
        """rows of points; neighbours become smooth faces. facing 1: they look away from the axis. lining: a colour for the inside too."""
        self.new()
        rows = [np.array(r, float) for r in rows]
        cols = col if isinstance(col, list) else [col] * len(rows)
        cols = [colour(c) if isinstance(c, str) else c for c in cols]
        n = len(rows[0])
        for i in range(len(rows) - 1):
            for k in range(n if closed else n - 1):
                j = (k + 1) % n
                q = [rows[i][k], rows[i][j], rows[i + 1][j], rows[i + 1][k]]
                c = np.array([cols[i], cols[i], cols[i + 1], cols[i + 1]])
                self.face(q if facing > 0 else q[::-1], role, c)
        if lining is not None:
            self.new()
            dark = colour(lining) if isinstance(lining, str) else lining
            for i in range(len(rows) - 1):
                for k in range(n if closed else n - 1):
                    j = (k + 1) % n
                    q = [rows[i][k], rows[i][j], rows[i + 1][j], rows[i + 1][k]]
                    self.face(q[::-1] if facing > 0 else q, role, dark)

    # ---- turned shapes
    def turn(self, profile, role, col, n=18, at=(0, 0, 0), squash=(1, 1), wave=None, lining=None, tilt=0., crease=False):
        """profile: (radius, height) from the bottom up. wave(angle, radius, height) moves a point: (radius factor, height added)."""
        a = np.arange(n) / n * TAU
        rows = []
        for r, h in profile:
            row = []
            for t in a:
                k, dz = wave(t, r, h) if wave else (1, 0)
                row.append((r * k * math.sin(t) * squash[0], r * k * math.cos(t) * squash[1], h + dz))
            rows.append(np.array(row)[::-1])     # so that the faces look outward
        rows = [self._tilt(r, tilt) + np.array(at, float) for r in rows]
        if crease:
            for i in range(len(rows) - 1):
                c = col if not isinstance(col, list) else col[i:i + 2]
                self.grid(rows[i:i + 2], role, c, True, 1, lining)
        else:
            self.grid(rows, role, col, True, 1, lining)

    @staticmethod
    def _tilt(p, degrees):
        if not degrees: return p
        t = math.radians(degrees); c, s = math.cos(t), math.sin(t)      # positive: the front goes up
        return np.stack([p[:, 0], p[:, 1] * c - p[:, 2] * s, p[:, 1] * s + p[:, 2] * c], 1)

    def dome(self, role, col, height=.7, wide=1.06, low=-.02, n=18, power=2.2, flat=.0, **more):
        """A cap that closes over the head. power 2 is round, more is boxier."""
        steps = 7
        prof = []
        for i in range(steps + 1):
            t = i / steps * math.pi / 2
            r = max(math.cos(t), 0) ** (2 / power) * wide
            prof.append((max(r, .0), low + (height - low) * max(math.sin(t), 0) ** (2 / power)))
        prof[-1] = (0, prof[-1][1] - flat)
        c = colour(col) if isinstance(col, str) else col
        self.turn(prof, role, [shade(c, .80 + .24 * i / steps) for i in range(steps + 1)], n, **more)

    def band(self, role, col, low=-.05, high=.12, wide=1.09, thick=.03, n=18, **more):
        """A strip round the head with an outer face and both edges."""
        c = colour(col) if isinstance(col, str) else col
        self.turn([(wide - thick, low), (wide, low + .01), (wide, high - .01), (wide - thick, high)], role,
                  [shade(c, .75), shade(c, .92), shade(c, 1.05), shade(c, 1.0)], n, **more)

    def brim(self, role, col, inner=1.0, outer=1.6, z=.0, drop=.12, thick=.03, n=20, wave=None, **more):
        """A flat ring that hangs down a little towards its edge, with an underside."""
        c = colour(col) if isinstance(col, str) else col
        mid = (inner + outer) / 2
        self.turn([(inner, z - thick), (mid, z - thick - drop * .35), (outer, z - thick - drop), (outer + .012, z - drop - thick / 2),
                   (outer, z - drop), (mid, z - drop * .35), (inner, z)][::1], role,
                  [shade(c, k) for k in (.55, .6, .7, .9, 1.05, 1.0, .88)], n, wave=wave, **more)

    # ---- parts
    def tube(self, path, r, role, col, n=6, closed=False, taper=None):
        self.new()
        path = [np.array(p, float) for p in path]
        rows = []
        m = len(path)
        up = v(0, 0, 1)
        for i, p in enumerate(path):
            a, b = (path[i - 1], path[(i + 1) % m]) if closed else (path[max(i - 1, 0)], path[min(i + 1, m - 1)])
            d = unit(b - a)
            x = np.cross(d, up)
            if np.linalg.norm(x) < .2: x = np.cross(d, v(0, 1, 0))
            x = unit(x); y = np.cross(x, d)
            k = taper[i] if taper else 1
            rows.append(np.array([p + (x * math.cos(t) + y * math.sin(t)) * r * k for t in np.arange(n) / n * TAU]))
        if closed: rows.append(rows[0])
        c = colour(col) if isinstance(col, str) else col
        for i in range(len(rows) - 1):
            mid = (rows[i].mean(0) + rows[i + 1].mean(0)) / 2
            for k in range(n):
                j = (k + 1) % n
                q = np.array([rows[i][k], rows[i][j], rows[i + 1][j], rows[i + 1][k]])
                self.face(q, role, c, q.mean(0) - mid)
        if not closed:
            for row, side in ((rows[0], path[0] - path[1]), (rows[-1], path[-1] - path[-2])):
                self.new(); self.face(row, role, shade(c, 1.1), side)

    def around(self, wide, z, n=18, tilt=0., start=0., end=TAU, wave=None):
        """Points on a ring round the head, for a rope or a garland. Angle 0 is the front, a quarter turn is the right side."""
        full = abs(end - start - TAU) < 1e-6
        out = []
        for k in range(n if full else n + 1):
            t = start + (end - start) * k / n
            dz = wave(t) if wave else 0
            out.append((wide * math.sin(t), wide * math.cos(t), z + dz))
        return list(self._tilt(np.array(out), tilt))

    def ball(self, at, r, role, col, n=8, rings=4, squash=(1, 1, 1)):
        """A bead, a berry or a rivet."""
        at = np.array(at, float)
        rows = []
        for i in range(rings + 1):
            t = -math.pi / 2 + math.pi * i / rings
            rows.append(np.array([(math.cos(t) * math.sin(a), math.cos(t) * math.cos(a), math.sin(t)) for a in np.arange(n) / n * TAU]) * r * np.array(squash) + at)
        c = colour(col) if isinstance(col, str) else col
        self.new()
        for i in range(rings):
            for k in range(n):
                j = (k + 1) % n
                q = np.array([rows[i][k], rows[i][j], rows[i + 1][j], rows[i + 1][k]])
                self.face(q, role, c * (.85 + .2 * (i + .5) / rings), q.mean(0) - at)

    def rivets(self, wide, z, count, r=.05, col='#d6dade', start=0., tilt=0.):
        for k in range(count):
            t = start + TAU * k / count
            p = self._tilt(np.array([(wide * math.sin(t), wide * math.cos(t), z)]), tilt)[0]
            self.ball(p, r, 'metal', col, 6, 3)

    def leaf(self, root, way, up, length, width, role, col, vein=None, bend=.15, thick=.015):
        """A leaf or a feather: a pointed blade with a fold along its middle, seen from both sides."""
        root, way, up = np.array(root, float), unit(np.array(way, float)), unit(np.array(up, float))
        side = unit(np.cross(way, up)); up = np.cross(side, way)
        c = colour(col) if isinstance(col, str) else col
        c2 = shade(c, 1.18) if vein is None else colour(vein)
        steps = ((0, .12), (.25, .8), (.5, 1.), (.75, .72), (1., .0))
        mid = [root + way * length * t + up * length * (bend * math.sin(t * math.pi) + .04) for t, _ in steps]
        left = [m - side * width / 2 * w - up * width * .16 * w for m, (_, w) in zip(mid, steps)]
        right = [m + side * width / 2 * w - up * width * .16 * w for m, (_, w) in zip(mid, steps)]
        for edge, face in ((left, 1), (right, 1), (left, -1), (right, -1)):
            self.new()
            for i in range(4):
                off = up * (thick / 2 * face)
                q = np.array([mid[i] + off, mid[i + 1] + off, edge[i + 1] + off, edge[i] + off])
                self.face(q, role, np.array([c2, c2, c, c]) * (1 if face > 0 else .72), up * face)

    def slab(self, outline, normal, thick, role, col, edge=None):
        """A flat piece with any outline (points in order), as thick as told, looking along the normal."""
        p = np.array(outline, float); n = unit(np.array(normal, float)) * thick / 2
        c = colour(col) if isinstance(col, str) else col
        e = shade(c, .8) if edge is None else colour(edge)
        mid = p.mean(0)
        for side in (1, -1):
            self.new()
            for k in range(len(p)):                       # a fan from the middle also fits star shapes such as cogs
                self.face([mid + n * side, p[k] + n * side, p[(k + 1) % len(p)] + n * side], role, c if side > 0 else shade(c, .75), n * side)
        for k in range(len(p)):
            self.new()
            a, b = p[k], p[(k + 1) % len(p)]
            self.face([a - n, b - n, b + n, a + n], role, e, np.cross(b - a, n) * (1 if self._turns(p, n) else -1))

    @staticmethod
    def _turns(p, n):
        return sum(np.cross(p[k] - p[0], p[(k + 1) % len(p)] - p[0]) for k in range(len(p))) @ n > 0

    def cog(self, at, normal, r, role, col, teeth=8, thick=.07, hole='#2b2724'):
        at, n = np.array(at, float), unit(np.array(normal, float))
        x = unit(np.cross(n, v(0, 0, 1)) if abs(n[2]) < .9 else np.cross(n, v(0, 1, 0))); y = np.cross(n, x)
        ring = []
        for k in range(teeth):
            for da, rr in ((-.30, .76), (-.18, 1.), (.18, 1.), (.30, .76)):
                t = (k + da) / teeth * TAU
                ring.append(at + (x * math.cos(t) + y * math.sin(t)) * r * rr)
        self.slab(ring, n, thick, role, col)
        eye = [at + n * (thick / 2 + .004) + (x * math.cos(t) + y * math.sin(t)) * r * .3 for t in np.arange(10) / 10 * TAU]
        self.new(); self.face_fan(eye, 'cloth', hole, n)

    def disc(self, at, normal, r, role, col, n=12):
        at, m = np.array(at, float), unit(np.array(normal, float))
        x = unit(np.cross(m, v(0, 0, 1)) if abs(m[2]) < .9 else np.cross(m, v(0, 1, 0))); y = np.cross(m, x)
        self.new(); self.face_fan([at + (x * math.cos(t) + y * math.sin(t)) * r for t in np.arange(n) / n * TAU], role, col, m)

    def face_fan(self, pts, role, col, out):
        mid = np.mean(pts, 0)
        for k in range(len(pts)): self.face([mid, pts[k], pts[(k + 1) % len(pts)]], role, col, out)

    def lens(self, at, normal, r, glass, rim='#8d949b', depth=.12):
        """A round glass in a metal ring."""
        at, m = np.array(at, float), unit(np.array(normal, float))
        x = unit(np.cross(m, v(0, 0, 1))); y = np.cross(m, x)
        a = np.arange(12) / 12 * TAU
        def ring(k, d): return np.array([at + m * d + (x * math.cos(t) + y * math.sin(t)) * r * k for t in a])
        c = colour(rim)
        rows = [ring(1., -.02), ring(1.04, depth * .6), ring(.98, depth), ring(.78, depth), ring(.76, depth * .7)]
        self.new()
        for i in range(4):
            for k in range(12):
                j = (k + 1) % 12
                q = np.array([rows[i][k], rows[i][j], rows[i + 1][j], rows[i + 1][k]])
                want = (q.mean(0) - at) - m * ((q.mean(0) - at) @ m) if i < 2 else m if i == 2 else -(q.mean(0) - at) + m * ((q.mean(0) - at) @ m)
                self.face(q, 'metal', shade(c, .9 + .1 * i), want)
        self.new(); g = colour(glass)
        mid = at + m * (depth * .85)
        for k in range(12):
            self.face([mid, rows[4][k], rows[4][(k + 1) % 12]], 'cloth', np.array([shade(g, 1.25), g, g]), m)

    # ---- finish
    def triangles(self): return sum(len(p) - 2 for p, *_ in self.faces)

    def normals(self):
        """Soft shading inside a group, up to a fold of 50 degrees."""
        flat = [unit(sum(np.cross(p[k] - p[0], p[k + 1] - p[0]) for k in range(1, len(p) - 1))) for p, *_ in self.faces]
        near = {}
        for f, (p, _, _, g) in enumerate(self.faces):
            for q in p: near.setdefault((g, *np.round(q, 4)), []).append(f)
        return [np.array([unit(sum(flat[o] for o in near[(g, *np.round(q, 4))] if flat[o] @ flat[f] > .64)) for q in p]) for f, (p, _, _, g) in enumerate(self.faces)]

    def uv(self, pts, role):
        material, how, (u0, v0, u1, v1), scale = SKINS[role]
        n = unit(np.cross(pts[1] - pts[0], pts[2] - pts[0]))
        y = v(0, 0, 1) - n * n[2]
        y = unit(y if np.linalg.norm(y) > .1 else v(0, 1, 0) - n * n[1])
        x = np.cross(y, n)
        q = np.stack([(pts - pts[0]) @ x, (pts - pts[0]) @ y], 1); q -= q.min(0)
        room = v(u1 - u0, v1 - v0); q = q * min(scale, *(room / np.maximum(q.max(0), 1e-9)))
        free = room - q.max(0)
        shift = v(self.rnd.random(), self.rnd.random()) * free
        if how == 'wood': shift = shift + v(self.rnd.randrange(8) * .0621 + .008, 0)
        return q + v(u0, v0) + shift

    def write(self, path, name, fit):
        """fit: a 4x4 matrix from hat space to the space of the #Head bone (Unity: left-handed). Mirrored matrices turn the faces round."""
        fit = np.array(fit, float); turn = fit[:3, :3]; mirrored = np.linalg.det(turn) < 0
        inv = np.linalg.inv(turn).T
        P, N, T, U, C, meshes = [], [], [], [], [], {}
        for (pts, role, col, _), nrm in zip(self.faces, self.normals()):
            uv = self.uv(pts, role)
            # Unity draws the side from which the corners run clockwise, in a left-handed space: the same order as here once the space is mirrored.
            p = pts @ turn.T + fit[:3, 3]; n = np.array([unit(q) for q in nrm @ inv.T])
            e1, e2, d1, d2 = p[1] - p[0], p[2] - p[0], uv[1] - uv[0], uv[2] - uv[0]
            det = d1[0] * d2[1] - d2[0] * d1[1]
            det = det if abs(det) > 1e-12 else 1e-12
            t0 = (e1 * d2[1] - e2 * d1[1]) / det; b0 = (e2 * d1[0] - e1 * d2[0]) / det
            base = len(P)
            for q, m, w, c in zip(p, n, uv, col):
                t = unit(t0 - m * (t0 @ m)); hand = 1. if np.cross(m, t) @ b0 > 0 else -1.
                P.append(q); N.append(m); U.append(w); T.append((*t, hand)); C.append((*np.clip(c, 0, 1), 1.))
            material = SKINS[role][0]; material = IRON_TEETH.get(material, material) if self.it else material
            ix = meshes.setdefault(f'{material}.{self.faction}', [])
            for k in range(1, len(pts) - 1):
                ix += (base, base + k, base + k + 1) if not mirrored else (base, base + k + 1, base + k)
        with open(path, 'wb') as out: out.write(pack(name, P, N, T, U, C, meshes))


def pack(name, P, N, T, U, C, meshes):
    def varint(n):
        n &= (1 << 64) - 1; out = bytearray()
        while n > 127: out.append(n & 127 | 128); n >>= 7
        out.append(n); return bytes(out)
    def num(f, n): return varint(f << 3) + varint(n)
    def data(f, b): return varint(f << 3 | 2) + varint(len(b)) + b
    def real(f, x): return varint(f << 3 | 5) + struct.pack('<f', x)
    node = num(1, -1) + data(2, name.encode()) + data(3, b'') + data(4, real(4, 1)) + data(5, real(1, 1) + real(2, 1) + real(3, 1)) + num(6, len(P))
    for prop, dim, vals in (('position', 3, P), ('normal', 3, N), ('tangent', 4, T), ('uv0', 2, U), ('color', 4, C)):
        node += data(7, data(1, prop.encode()) + num(2, 4) + num(3, dim) + data(4, np.array(vals, '<f4').tobytes()))
    for material, ix in meshes.items():
        node += data(8, data(1, b''.join(map(varint, ix))) + data(2, material.encode()))
    return zlib.compress(data(3, node), 6)
