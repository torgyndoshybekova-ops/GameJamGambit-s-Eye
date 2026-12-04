"""
enemy_kit: shared toolkit of the seven bestiary enemies (SM_Enemy_*.py).

On top of horse_art it adds
  * Field:  a small signed-distance "clay" (limbs, balls, cuts, smooth blends) that is meshed
            with surface nets, decimated to an exact triangle budget and snapped back onto the
            clay, so ~500 triangles still follow the sculpted form;
  * Part:   a MeshBuilder with a smooth/flat flag and an optional sculpted normal per vertex;
  * finish: hierarchy, AO, budget / bounds checks, FBX, preview and .blend of one enemy.

Enemy conventions (they differ from the rest of the set, see README.md):
  * the face looks toward +Y, i.e. toward the player (Unity -Z);
  * the root SM_Enemy_<Name> is an empty at (0, 0, 0) on the floor; every part that game code
    moves or hides is a separate child with its own pivot;
  * everything stays inside the 1 x 1 m cell and under BUDGET triangles.
"""
import math
import os
import sys
from math import cos, pi, sin, tau

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import horse_art as H  # noqa: E402

BUDGET = 1490            # 1500 minus the blob-shadow quad and a little air
ENEMY_DIR = os.path.join(H.MODELS_DIR, "Enemies")
BACKGROUND = "#22334D"   # the concept sheets' dark blue
V = Vector


def lerp(a, b, t):
    return a + (b - a) * t


def bezier(points, n):
    """n + 1 points along a Catmull-Rom curve through `points`."""
    p = [V(q) for q in points]
    p = [2 * p[0] - p[1]] + p + [2 * p[-1] - p[-2]]
    out = []
    for i in range(n + 1):
        s = (len(p) - 3) * i / n
        k = min(int(s), len(p) - 4)
        t = s - k
        a, b, c, d = p[k:k + 4]
        out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t
                         + (3 * b - a - 3 * c + d) * t ** 3))
    return out


# ----------------------------------------------------------------------------- clay
class Field:
    """Signed distance field built from primitives. Each call blends into the clay with
    smoothness k; the cut_* calls carve."""

    def __init__(self):
        self.ops = []      # (bbox centre, bbox half, fn(P) -> d, k, sign)

    def _add(self, lo, hi, fn, k, cut):
        self.ops.append((np.array(lo, float), np.array(hi, float), fn, k, cut))
        return self

    def cone(self, a, b, ra, rb, k=.02, cut=False):
        a, b = np.array(a, float), np.array(b, float)
        ab = b - a
        L = max(float(ab @ ab), 1e-12)

        def fn(p):
            t = np.clip(((p - a) @ ab) / L, 0, 1)
            return np.linalg.norm(p - a - t[..., None] * ab, axis=-1) - (ra + (rb - ra) * t)
        r = max(ra, rb)
        return self._add(np.minimum(a, b) - r, np.maximum(a, b) + r, fn, k, cut)

    def limb(self, points, radii, k=.02, joint=None, cut=False):
        for i in range(len(points) - 1):
            self.cone(points[i], points[i + 1], radii[i], radii[i + 1],
                      k if i == 0 or joint is None else joint, cut)
        return self

    def ball(self, centre, radii, k=.02, rot=None, cut=False):
        """Ellipsoid; rot = (rx, ry, rz) degrees."""
        c = np.array(centre, float)
        r = np.array([radii] * 3 if isinstance(radii, (int, float)) else radii, float)
        m = None
        if rot:
            m = np.array(_euler(rot).to_3x3())   # world = m @ local

        def fn(p):
            q = p - c
            if m is not None:
                q = q @ m
            k0 = np.linalg.norm(q / r, axis=-1)
            k1 = np.linalg.norm(q / (r * r), axis=-1)
            return np.where(k1 > 1e-9, k0 * (k0 - 1) / np.maximum(k1, 1e-9), -r.min())
        R = np.full(3, r.max()) if rot else r
        return self._add(c - R, c + R, fn, k, cut)

    def box(self, centre, half, k=.02, rot=None, bevel=.01, cut=False):
        c, h = np.array(centre, float), np.array(half, float) - bevel
        m = np.array(_euler(rot).to_3x3()) if rot else None

        def fn(p):
            q = p - c
            if m is not None:
                q = q @ m
            q = np.abs(q) - h
            return (np.linalg.norm(np.maximum(q, 0), axis=-1)
                    + np.minimum(q.max(axis=-1), 0) - bevel)
        R = np.full(3, np.linalg.norm(h) + bevel)
        return self._add(c - R, c + R, fn, k, cut)

    def floor(self, z=0.0, k=.0):
        """Cut everything under the floor of the cell (feet stand flat on it)."""
        return self.box((0, 0, z - .5), (2, 2, .5), k, bevel=0, cut=True)

    def mirror(self, fn):
        """Call fn(side) for both sides (+1, -1)."""
        for s in (1, -1):
            fn(s)
        return self

    @staticmethod
    def _blend(d, e, k, cut):
        if cut:
            d, e = -d, e
        h = np.clip(.5 + .5 * (d - e) / max(k, 1e-5), 0, 1) if k > 0 else (d > e).astype(d.dtype)
        out = d + (e - d) * h - k * h * (1 - h)
        return -out if cut else out

    def __call__(self, p):
        p = np.asarray(p, float)
        d = np.full(p.shape[:-1], 1.0)
        for lo, hi, fn, k, cut in self.ops:
            d = self._blend(d, fn(p), k, cut)
        return d

    def gradient(self, p, e=1e-3):
        g = np.stack([self(p + np.eye(3)[i] * e) - self(p - np.eye(3)[i] * e) for i in range(3)], -1)
        return g / np.maximum(np.linalg.norm(g, axis=-1, keepdims=True), 1e-9)

    def dense(self, res):
        """Surface nets: (verts, quads) of the zero level."""
        solid = [op for op in self.ops if not op[4]]
        lo = np.min([o[0] for o in solid], 0) - 3 * res
        hi = np.max([o[1] for o in solid], 0) + 3 * res
        n = np.ceil((hi - lo) / res).astype(int) + 1
        axes = [lo[i] + res * np.arange(n[i]) for i in range(3)]
        D = np.full(n, 1.0)
        for a, b, fn, k, cut in self.ops:
            m = k + 4 * res
            s = tuple(slice(max(0, int((a[i] - m - lo[i]) / res)),
                            max(0, int((b[i] + m - lo[i]) / res) + 2)) for i in range(3))
            if any(q.start >= n[i] or q.stop <= 0 for i, q in enumerate(s)):
                continue
            P = np.stack(np.meshgrid(*[axes[i][s[i]] for i in range(3)], indexing="ij"), -1)
            if P.size:
                D[s] = self._blend(D[s], fn(P), k, cut)
        return surface_nets(D, lo, res)


def surface_nets(D, lo, res):
    inside = D < 0
    cells = tuple(x - 1 for x in D.shape)
    acc = np.zeros(cells + (3,))
    cnt = np.zeros(cells)
    corner = [(i, j, k) for i in (0, 1) for j in (0, 1) for k in (0, 1)]

    def view(A, c):
        return A[c[0]:c[0] + cells[0], c[1]:c[1] + cells[1], c[2]:c[2] + cells[2]]
    for a in corner:
        for ax in range(3):
            if a[ax]:
                continue
            b = list(a)
            b[ax] = 1
            da, db = view(D, a), view(D, b)
            cross = (da < 0) != (db < 0)
            t = np.where(cross, da / np.where(cross, da - db, 1), 0)
            for i in range(3):
                acc[..., i] += np.where(cross, a[i] + (t if i == ax else 0), 0)
            cnt += cross
    active = cnt > 0
    index = np.full(cells, -1)
    index[active] = np.arange(int(active.sum()))
    where = np.argwhere(active)
    verts = lo + res * (where + acc[active] / cnt[active][:, None])
    quads = []
    for ax in range(3):
        u, w = (ax + 1) % 3, (ax + 2) % 3
        s0, s1 = [slice(None)] * 3, [slice(None)] * 3
        s0[ax], s1[ax] = slice(0, -1), slice(1, None)
        a, b = inside[tuple(s0)], inside[tuple(s1)]
        for flip, mask in ((False, a & ~b), (True, ~a & b)):
            e = np.argwhere(mask)
            e = e[(e[:, u] > 0) & (e[:, w] > 0) & (e[:, u] < cells[u]) & (e[:, w] < cells[w])]
            ring = []
            for du, dw in ((-1, -1), (0, -1), (0, 0), (-1, 0)):
                c = e.copy()
                c[:, u] += du
                c[:, w] += dw
                ring.append(index[c[:, 0], c[:, 1], c[:, 2]])
            q = np.stack(ring, 1)
            quads.append(q[:, ::-1] if flip else q)
    return verts, np.concatenate(quads)


def _decimate(verts, faces, tris, weights=None, symmetry=False):
    """Collapse to `tris` triangles. weights (0..1 per vertex): how much of its detail to keep."""
    me = bpy.data.meshes.new("clay")
    me.from_pydata([tuple(v) for v in verts], [], [tuple(int(i) for i in f) for f in faces])
    ob = bpy.data.objects.new("clay", me)
    bpy.context.scene.collection.objects.link(ob)
    total = sum(len(f) - 2 for f in faces)
    mod = ob.modifiers.new("d", 'DECIMATE')
    mod.use_collapse_triangulate = True
    mod.use_symmetry = symmetry
    if weights is not None:
        vg = ob.vertex_groups.new(name="w")
        steps = np.round(np.clip(weights, .05, 1) * 20) / 20     # 0 would lock the vertex
        for s in np.unique(steps):
            vg.add([int(i) for i in np.nonzero(steps == s)[0]], float(s), 'REPLACE')
        mod.vertex_group = "w"
        mod.vertex_group_factor = 1.0
        mod.invert_vertex_group = True                           # high weight = keep detail
    lo_r, hi_r, best = 0.0, min(1.0, 4 * tris / total), None
    for _ in range(12):     # the ratio is only approximate: bisect onto the budget
        mod.ratio = (lo_r + hi_r) / 2
        dg = bpy.context.evaluated_depsgraph_get()
        dg.update()
        out = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        n = sum(len(p.vertices) - 2 for p in out.polygons)
        if n <= tris:
            best = ([tuple(v.co) for v in out.vertices], [tuple(p.vertices) for p in out.polygons])
            lo_r = mod.ratio
        else:
            hi_r = mod.ratio
        bpy.data.meshes.remove(out)
        if n == tris:
            break
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    if best is None:        # too much is protected for such a small budget
        return _decimate(verts, faces, tris, None if weights is None else weights * .7, symmetry)
    return best


def _euler(deg):
    from mathutils import Euler
    return Euler([math.radians(a) for a in deg], 'XYZ').to_matrix().to_4x4()


def place(loc=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    s = (scale,) * 3 if isinstance(scale, (int, float)) else scale
    return Matrix.Translation(V(loc)) @ _euler(rot) @ Matrix.Diagonal((*s, 1))


# ----------------------------------------------------------------------------- mesh part
class Part(H.MeshBuilder):
    """MeshBuilder + smooth flag per face + optional explicit normal per vertex.
    `with part.at(matrix):` transforms everything added inside the block."""

    def __init__(self, smooth=True):
        super().__init__()
        self.smooth = smooth
        self.face_smooth = []
        self.normals = {}

    def face(self, idx, role):
        super().face(idx, role)
        self.face_smooth.append(self.smooth)

    def face_to(self, points, role, toward):
        """Polygon from points, wound so that it faces `toward`."""
        p = [V(q) for q in points]
        n = V()
        for i in range(len(p)):
            n += p[i].cross(p[(i + 1) % len(p)])
        if n.dot(V(toward)) < 0:
            p.reverse()
        self.face([self.vert(q) for q in p], role)

    def mark(self):
        return len(self.verts)

    def xform(self, start, matrix):
        nm = matrix.to_3x3().inverted().transposed()
        for i in range(start, len(self.verts)):
            self.verts[i] = matrix @ self.verts[i]
            if i in self.normals:
                self.normals[i] = (nm @ self.normals[i]).normalized()

    def at(self, *args, **kw):
        part = self

        class Block:
            def __enter__(self):
                self.start = part.mark()

            def __exit__(self, *exc):
                part.xform(self.start, args[0] if args and isinstance(args[0], Matrix) else place(*args, **kw))
        return Block()

    def flat(self, value=True):
        part, old = self, self.smooth

        class Block:
            def __enter__(self):
                part.smooth = not value

            def __exit__(self, *exc):
                part.smooth = old
        return Block()

    # -- sculpted clay
    def sculpt(self, field, tris, role, res=.008, keep=None, snap=1.0, swell=.0, symmetry=False,
               shade=True, rough=None):
        """Mesh the clay with at most `tris` triangles. role: name or fn(centre, normal) -> name.
        keep(P) -> 0..1 protects detail. swell pushes the hull out a little (chords of a
        coarse hull sit inside the clay). shade: sculpted normals (smooth faces only)."""
        verts, quads = field.dense(res)
        P = verts
        for _ in range(2):
            P = P - field(P)[:, None] * field.gradient(P)
        w = None if keep is None else np.clip(keep(P), 0, 1)
        if rough is not None:
            P = P + field.gradient(P) * rough(P)[:, None]
        lv, lf = _decimate(P, quads, tris, w, symmetry)
        L = np.array(lv)
        if rough is None:
            for _ in range(3):
                d = field(L) - swell
                L = L - snap * np.clip(d, -.012, .012)[:, None] * field.gradient(L)
        N = field.gradient(L)
        base = len(self.verts)
        for p, n in zip(L, N):
            i = self.vert(p)
            if self.smooth and shade:
                self.normals[i] = V(n)
        for f in lf:
            idx = [base + i for i in f]
            if callable(role):
                c = sum((self.verts[i] for i in idx), V()) / len(idx)
                a, b, d = (self.verts[i] for i in idx[:3])
                r = role(c, (b - a).cross(d - a).normalized())
            else:
                r = role
            self.face(idx, r)
        return base

    # -- rock plates
    def plates(self, field, cells, crack="Lava", plate="Coal", depth=.012, lift=(.010, .024), inset=(.13, .22),
               bare=None, bare_role=None, keep=None, res=.009, seed=1, base_tris=None):
        """Faceted stone plates with glowing seams. The clay is reduced to ~`cells` vertices: the
        hull itself (sunk by `depth`) is the glowing crack layer, every hull vertex becomes one
        plate (its dual cell, inset and lifted into a low facet). bare(P) -> bool leaves cells
        without a plate (mouth, eyes); their hull faces take bare_role(centre) if given."""
        import random
        rng = random.Random(seed)
        verts, quads = field.dense(res)
        P = verts
        for _ in range(2):
            P = P - field(P)[:, None] * field.gradient(P)
        w = None if keep is None else np.clip(keep(P), 0, 1)
        lv, lf = _decimate(P, quads, base_tris or 2 * cells, w)
        L = np.array(lv)
        for _ in range(3):
            L = L - np.clip(field(L), -.012, .012)[:, None] * field.gradient(L)
        N = field.gradient(L)
        bm = bmesh.new()
        bv = [bm.verts.new(tuple(p)) for p in L]
        for f in lf:
            try:
                bm.faces.new([bv[i] for i in f])
            except ValueError:
                pass
        bm.faces.ensure_lookup_table()
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        cen = {f: sum((V(L[v.index]) for v in f.verts), V()) / len(f.verts) for f in bm.faces}
        naked = set() if bare is None else {i for i, b in enumerate(bare(L)) if b}
        with self.flat():
            base = {}
            for v in bm.verts:
                base[v.index] = self.vert(V(L[v.index]) - V(N[v.index]) * depth)
            for f in bm.faces:
                c = cen[f]
                role = crack
                if bare_role and all(v.index in naked for v in f.verts):
                    role = bare_role(c) or crack
                self.face([base[v.index] for v in f.verts], role)
            for v in bm.verts:
                if v.index in naked or not v.link_loops:
                    continue
                ring, l0 = [], v.link_loops[0]
                l = l0
                for _ in range(64):         # walk the faces round v in order
                    ring.append(l.face)
                    l = l.link_loop_prev.link_loop_radial_next
                    if l.vert != v:
                        l = None
                        break
                    if l == l0:
                        break
                if l is None or len(ring) < 3:
                    continue
                n, c0 = V(N[v.index]), V(L[v.index])
                h, t = rng.uniform(*lift), rng.uniform(*inset)
                rim = []
                for f in ring:
                    p = cen[f].lerp(c0, t)
                    p = p - n * (p - c0).dot(n) * .8
                    rim.append(self.vert(p + n * h * .35))
                apex = self.vert(c0 + n * h)
                for i in range(len(rim)):
                    q = [rim[i], rim[(i + 1) % len(rim)], apex]
                    A, B, C = (self.verts[k] for k in q)
                    self.face(q if (B - A).cross(C - A).dot(n) > 0 else q[::-1], plate)
        bm.free()

    # -- primitives
    def tube(self, points, radii, role, n=5, cap=True, phase=0.0, ref=None, twist=0.0):
        """Tube through points; one radius fewer than points ends it in a tip."""
        tip = len(radii) < len(points)
        return H.add_tube(self, points, radii, n, role, cap_start=role if cap else None, tip=tip,
                          end_cap=None if tip or not cap else role, phase=phase, ref=ref, twist=twist)

    def orb(self, centre, radii, role, n=8, rings=3, rot=(0, 0, 0), phase=0.0):
        r = (radii,) * 3 if isinstance(radii, (int, float)) else radii
        with self.at(place(centre, rot, r)):
            prof = [(sin(pi * i / (rings + 1)), -cos(pi * i / (rings + 1))) for i in range(rings + 2)]
            prof[0], prof[-1] = (0, -1), (0, 1)
            H.add_lathe(self, prof, n, [role] * (rings + 1), phase)

    def dome(self, centre, radii, role, n=8, rings=2, toward=(0, 1, 0), cover=.5):
        """Open spherical cap bulging `toward` (eyes: no triangles wasted inside the skull)."""
        r = (radii,) * 3 if isinstance(radii, (int, float)) else radii
        z = V(toward).normalized()
        m = z.to_track_quat('Z', 'Y').to_matrix().to_4x4()
        with self.at(Matrix.Translation(V(centre)) @ m @ Matrix.Diagonal((*r, 1))):
            loops = []
            for k in range(rings):
                a = pi * cover * (1 - k / rings)
                loops.append([self.vert((sin(a) * cos(tau * j / n), sin(a) * sin(tau * j / n), cos(a)))
                              for j in range(n)])
            top = self.vert((0, 0, 1))
            for A, B in zip(loops, loops[1:]):
                for j in range(n):
                    self.face((A[j], A[(j + 1) % n], B[(j + 1) % n], B[j]), role)
            for j in range(n):
                self.face((loops[-1][j], loops[-1][(j + 1) % n], top), role)

    def box(self, centre, half, role, rot=(0, 0, 0), taper=1.0, open_bottom=False):
        x, y, z = half
        with self.at(place(centre, rot)):
            c = [self.vert((i * x, j * y, -z)) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            t = [self.vert((i * x * taper, j * y * taper, z)) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            for i in range(4):
                self.face((c[i], c[(i + 1) % 4], t[(i + 1) % 4], t[i]), role)
            self.face(t, role)
            if not open_bottom:
                self.face(c[::-1], role)

    def slab(self, contour, offset, role, back=True, side_role=None):
        """Extruded polygon; contour counter-clockwise seen from its front (-offset) side."""
        o = V(offset)
        front = [self.vert(p) for p in contour]
        rear = [self.vert(V(p) + o) for p in contour]
        n = len(front)
        self.face(front, role)
        if back:
            self.face(rear[::-1], role)
        for i in range(n):
            self.face((front[i], rear[i], rear[(i + 1) % n], front[(i + 1) % n]), side_role or role)

    def ribbon(self, spine, widths, side, role, double=False, lift=0.0):
        """Flat strip along spine. side: direction (or list) of its width; tips where width = 0."""
        rows = []
        for i, p in enumerate(spine):
            s = V(side[i] if isinstance(side, list) else side).normalized()
            w = widths[i]
            p = V(p)
            rows.append([self.vert(p)] if w <= 1e-6 else [self.vert(p - s * w), self.vert(p + s * w)])
        for A, B in zip(rows, rows[1:]):
            idx = A + B[::-1]
            if len(idx) >= 3:
                self.face(idx, role)
                if double:
                    self.face([self.vert(self.verts[i]) for i in idx][::-1], role)

    def sheet(self, grid, role, thick=0.0, closed=False, back_role=None):
        """Quad grid (rows of points). thick > 0 adds an inner skin so cloth has two sides."""
        rows = [[self.vert(p) for p in row] for row in grid]
        n = len(rows[0])
        span = range(n if closed else n - 1)
        for A, B in zip(rows, rows[1:]):
            for j in span:
                k = (j + 1) % n
                self._quad(A[j], A[k], B[k], B[j], role)
        if thick:
            nor = {i: V() for r in rows for i in r}
            for A, B in zip(rows, rows[1:]):
                for j in span:
                    k = (j + 1) % n
                    q = [A[j], A[k], B[k], B[j]]
                    nn = (self.verts[q[2]] - self.verts[q[0]]).cross(self.verts[q[3]] - self.verts[q[1]])
                    for i in q:
                        nor[i] += nn
            inner = [[self.vert(self.verts[i] - nor[i].normalized() * thick) for i in r] for r in rows]
            for A, B in zip(inner, inner[1:]):
                for j in span:
                    k = (j + 1) % n
                    self._quad(B[j], B[k], A[k], A[j], back_role or role)
        return rows

    def _quad(self, a, b, c, d, role):
        out = []
        for i in (a, b, c, d):
            if not out or (self.verts[i] - self.verts[out[-1]]).length > 1e-6:
                out.append(i)
        if len(out) > 2 and (self.verts[out[0]] - self.verts[out[-1]]).length <= 1e-6:
            out.pop()
        if len(out) >= 3:
            self.face(out, role)

    # -- object
    def tris(self):
        return sum(len(f) - 2 for f in self.faces)

    def build(self, name, parent=None, location=(0, 0, 0), order=(), outward=True):
        """outward=False keeps closed pieces wound as drawn (a shell seen from inside)."""
        # Material slots: `order` first (the order the Unity prefabs already expect).
        used = [r for r in self.roles if self.roles.index(r) in set(self.face_roles)]
        roles = [r for r in order if r in used] + [r for r in used if r not in order]
        remap = {self.roles.index(r): roles.index(r) for r in roles}
        seq = sorted(range(len(self.faces)), key=lambda i: remap[self.face_roles[i]])
        self.faces = [self.faces[i] for i in seq]
        self.face_smooth = [self.face_smooth[i] for i in seq]
        self.face_roles = [remap[self.face_roles[i]] for i in seq]
        self.roles = roles
        if outward:
            self._outward()
        for i, p in enumerate(self.verts):      # nothing may sink into the board
            if p.z < 0:
                self.verts[i] = V((p.x, p.y, 0.0))
        off = V(location)
        used_v = sorted({i for f in self.faces for i in f})
        new = {o: n for n, o in enumerate(used_v)}
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(self.verts[i] - off) for i in used_v], [],
                       [tuple(new[i] for i in f) for f in self.faces])
        if me.validate(verbose=True):
            raise RuntimeError("Mesh %s had invalid geometry" % name)
        for r in roles:
            me.materials.append(H.material(r))
        me.polygons.foreach_set("material_index", self.face_roles)
        me.polygons.foreach_set("use_smooth", self.face_smooth)
        H._box_uv(me)
        me.update()
        if self.normals:
            back = {n: o for o, n in new.items()}
            split = []
            for p in me.polygons:
                for vi in p.vertices:
                    n = self.normals.get(back[vi]) if p.use_smooth else None
                    split.append(tuple(n) if n is not None else (0.0, 0.0, 0.0))
            me.normals_split_custom_set(split)
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.parent = parent
        ob.location = off
        return ob

    def _outward(self):
        """Closed pieces must face outward; open sheets keep the winding they were drawn with."""
        owner = {}
        for fi, f in enumerate(self.faces):
            for a, b in zip(f, f[1:] + f[:1]):
                owner.setdefault(frozenset((a, b)), []).append(fi)
        seen = set()
        for s in range(len(self.faces)):
            if s in seen:
                continue
            stack, isle, closed = [s], [], True
            seen.add(s)
            while stack:
                f = stack.pop()
                isle.append(f)
                loop = self.faces[f]
                for a, b in zip(loop, loop[1:] + loop[:1]):
                    near = owner[frozenset((a, b))]
                    closed &= len(near) == 2
                    for g in near:
                        if g not in seen:
                            seen.add(g)
                            stack.append(g)
            if not closed:
                continue
            vol = 0.0
            for f in isle:
                p = [self.verts[i] for i in self.faces[f]]
                vol += sum(p[0].dot(p[i].cross(p[i + 1])) for i in range(1, len(p) - 1))
            if vol < 0:
                for f in isle:
                    self.faces[f] = self.faces[f][::-1]


# ----------------------------------------------------------------------------- enemy
def start(name, palette):
    """Fresh scene. palette: role -> (hex, roughness[, {emit, metal, alpha}])."""
    H.reset_scene(name)
    theme = H.THEMES[H.DEFAULT_THEME]
    theme.update(palette)
    theme["PreviewGround"] = (BACKGROUND, 1.0)
    theme["PreviewTile"] = ("#35343E", .8)
    theme["PreviewTileTop"] = ("#44424A", .8)
    H._set_world(bpy.context.scene.world, H.DEFAULT_THEME)
    root = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(root)
    return root


def finish(root, objs, shots, ao=None, pose=None):
    """AO, checks, FBX, preview, .blend. ao: {object name: dict(bake_ao kwargs)} overrides.
    pose(active): put separate parts into their action pose for the preview (True) and back."""
    opts = H.options()
    name = root.name
    bpy.context.view_layer.update()
    for o in objs:
        kw = dict(distance=.14, samples=64, ground_z=0.0, strength=1.35, floor=.32)
        kw.update((ao or {}).get(o.name, {}))
        H.bake_ao(o, **kw)
    tris = H.report(name, objs, (1, BUDGET))
    for o in objs:
        print("[enemy]   %-10s %4d tris  pivot (%.3f, %.3f, %.3f)  %s" % (
            o.name, H.tri_count([o]), *o.location, ", ".join(m.name for m in o.data.materials)))
    if tris > BUDGET:
        raise SystemExit("%s: %d triangles, budget %d" % (name, tris, BUDGET))
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    reach = max(max(abs(p.x), abs(p.y)) for p in pts)
    low = min(p.z for p in pts)
    if reach > .5 + 1e-4 or low < -1e-4:
        raise SystemExit("%s leaves the cell: reach %.3f, lowest %.4f" % (name, reach, low))
    print("[enemy] %s: %d tris, reach %.3f, z %.3f..%.3f" % (name, tris, reach, low, max(p.z for p in pts)))
    if opts.export:
        old = H.MODELS_DIR
        H.MODELS_DIR = ENEMY_DIR
        H.export_fbx([root], name + ".fbx")
        H.MODELS_DIR = old
    if opts.render:
        if pose:
            pose(True)
        preview(name, root, shots)
        if pose:
            pose(False)
    if opts.save:
        for o in list(bpy.data.objects):
            if o.name.startswith("Preview"):
                bpy.data.objects.remove(o)
        H.save_blend(name)
    return tris


# ----------------------------------------------------------------------------- preview
def preview_tile():
    """Preview only: the board cell under the enemy."""
    t = Part(smooth=False)
    for half, z0, z1, role in ((.5, -.10, -.016, "PreviewTile"), (.485, -.016, -.0005, "PreviewTile")):
        a = [t.vert((i * .5, j * .5, z0)) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        b = [t.vert((i * half, j * half, z1)) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for i in range(4):
            t.face((a[i], a[(i + 1) % 4], b[(i + 1) % 4], b[i]), role)
        t.face(b, "PreviewTileTop" if z1 > -.01 else role)
    return t.build("PreviewTile")


def studio():
    """In-game sun and fill, plus the warm and cool backlight that Horse/Ride Surface adds."""
    rig = H.preview_rig(H.DEFAULT_THEME)
    bpy.data.objects.remove(rig.ground)
    rig.key.data.energy = 3.0
    rig.fill.data.energy = 1.7
    rims = []
    for nm, energy, col in (("PreviewRimWarm", 3.4, (1.0, .62, .25)), ("PreviewRimCool", 2.4, (.30, .58, 1.0))):
        ld = bpy.data.lights.new(nm, 'SUN')
        ld.energy, ld.color, ld.use_shadow = energy, col, True
        ob = bpy.data.objects.new(nm, ld)
        rig.coll.objects.link(ob)
        rims.append(ob)
    return rig, rims


def aim_camera(rig, rims, yaw, elev, look, dist, res):
    yr, er = math.radians(yaw), math.radians(elev)
    back = V((sin(yr) * cos(er), cos(yr) * cos(er), sin(er)))
    rig.cam.data.lens = 60
    rig.cam.location = V(look) + back * dist
    rig.cam.rotation_euler = (-back).to_track_quat('-Z', 'Y').to_euler()
    fwd = V((-sin(yr), -cos(yr), 0))
    right = fwd.cross(V((0, 0, 1)))
    for ob, (a, b, c) in ((rig.key, H._KEY), (rig.fill, (.35, .75, -.5)),
                          (rims[0], (.85, -.62, -.30)), (rims[1], (-.85, -.62, -.22))):
        ob.rotation_euler = (right * a + fwd * b + V((0, 0, c))).to_track_quat('-Z', 'Y').to_euler()
    r = bpy.context.scene.render
    r.resolution_x, r.resolution_y = res


def bloom(path, amount=.55, knee=.62):
    """Soft glow round the bright pixels (the game's post-processing profiles use Bloom)."""
    im = bpy.data.images.load(path, check_existing=False)
    w, h = im.size
    a = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)
    rgb = a[..., :3]
    sat = rgb.max(-1) - rgb.min(-1)
    hot = rgb * np.clip((rgb.max(-1) - knee) / (1 - knee), 0, 1)[..., None] * np.clip(sat * 2.2 + .12, 0, 1)[..., None]
    glow = np.zeros_like(rgb)
    for rad, g in ((max(2, w // 160), .5), (max(3, w // 55), .35), (max(4, w // 22), .25)):
        b = hot
        for _ in range(3):
            for ax in (0, 1):
                c = np.cumsum(np.pad(b, [(rad + 1, rad) if i == ax else (0, 0) for i in range(3)], mode="edge"),
                              axis=ax, dtype=np.float64)
                n = b.shape[ax]
                b = ((np.take(c, range(2 * rad + 1, 2 * rad + 1 + n), ax)
                      - np.take(c, range(0, n), ax)) / (2 * rad + 1)).astype(np.float32)
        glow += b * g
    a[..., :3] = 1 - (1 - np.clip(rgb, 0, 1)) * (1 - np.clip(glow * amount, 0, 1))
    im.pixels.foreach_set(a.ravel())
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)


def dress(mat):
    """Preview material: AO multiply; alpha where the palette asks for it."""
    role = mat.name[2:].split(".")[0]
    spec = H.THEMES[H.DEFAULT_THEME].get(role)
    H.show_vertex_ao(mat)
    extra = spec[2] if spec and len(spec) > 2 else {}
    mat.use_backface_culling = True
    if "alpha" in extra:
        H._principled(mat).inputs["Alpha"].default_value = extra["alpha"]
        mat.surface_render_method = 'BLENDED'


def preview(name, root, shots):
    """shots: list of dict(yaw, elev, look, dist[, res, before]). Panels go side by side into
    Art/Source/<name>_preview.png; the first one is the game camera (51 degrees)."""
    tile = preview_tile()
    rig, rims = studio()
    for me in bpy.data.meshes:
        if me.color_attributes.get(H.AO_ATTR) is None and len(me.vertices):
            attr = me.color_attributes.new(H.AO_ATTR, 'FLOAT_COLOR', 'POINT')
            for d in attr.data:
                d.color = (1, 1, 1, 1)
    for mat in bpy.data.materials:
        if mat.name.startswith("M_"):
            dress(mat)
    import tempfile
    tmp = tempfile.mkdtemp(prefix="enemy_")
    close = os.environ.get("ENEMY_CLOSE")        # debugging: "yaw,elev,x,y,z,dist" adds a panel
    if close:
        c = [float(x) for x in close.split(",")]
        shots = list(shots) + [dict(yaw=c[0], elev=c[1], look=c[2:5], dist=c[5])]
    paths = []
    for i, s in enumerate(shots):
        if s.get("before"):
            s["before"]()
            bpy.context.view_layer.update()
        aim_camera(rig, rims, s.get("yaw", 0), s.get("elev", 51), s.get("look", (0, 0, .36)),
                   s.get("dist", 2.45), s.get("res", (900, 900)))
        paths.append(H.render_still(os.path.join(tmp, "p%d.png" % i)))
        bloom(paths[-1])
    out = H.preview_path(name)
    H.stitch(paths, out, 10, H.hex_to_srgb01(BACKGROUND))
    bpy.data.objects.remove(tile)
    print("[enemy] preview", out)
    return out
