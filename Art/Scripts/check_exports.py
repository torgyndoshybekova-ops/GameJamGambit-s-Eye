"""
check_exports: re-imports every FBX in Unity/Assets/_Project/Art/Models and checks it
against the art standard: hierarchy, triangle budget, materials, pivot (bottom centre),
identity root transforms, and for the animated files (mimic, knight) that the take has the
right name and length, keys only the intended children and matches the source .blend
frame by frame. It also checks the closed mimic against the rune tile's plate and looks
for interpenetration (teeth, jaws, throat, eye) over the whole bite.

  blender -b -P Art/Scripts/check_exports.py
Exit code 1 if any check fails.
"""
import math
import os
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE)
import horse_art as H  # noqa: E402

# file -> (budget, expected object names, pivot rule)
EXPECT = {
    "SM_Tile_Floor_00.fbx": ((200, 500), ["SM_Tile_Floor_00"], "centre"),
    "SM_Tile_Floor_01.fbx": ((200, 500), ["SM_Tile_Floor_01"], "centre"),
    "SM_Tile_Floor_02.fbx": ((200, 500), ["SM_Tile_Floor_02"], "centre"),
    "SM_Tile_Floor_03.fbx": ((200, 500), ["SM_Tile_Floor_03"], "centre"),
    "SM_Tile_Rune.fbx": ((200, 500), ["SM_Tile_Rune", "SM_Tile_Rune_Glyph"], "centre"),
    "SM_Tile_Mimic.fbx": ((1000, 2000), ["SM_Tile_Mimic", "SM_Tile_Mimic_JawFar",
                                         "SM_Tile_Mimic_JawNear"], "centre"),
    "SM_Wall.fbx": ((0, 1000), ["SM_Wall"], "centre"),
    "SM_Torch.fbx": ((0, 1000), ["SM_Torch", "SM_Torch_Flame"], "wall"),
    "SM_Knight.fbx": ((3000, 5000), ["SM_Knight", "SM_Knight_Body"], "base"),
    "SM_Knight_Hero.fbx": ((15000, 25000), ["SM_Knight_Hero", "SM_Knight_Hero_Body"], "base"),
    "SM_Column.fbx": ((0, 1000), ["SM_Column"], "centre"),
    "SM_Bridge_Edge.fbx": ((0, 1000), ["SM_Bridge_Edge"], "deck"),
    "SM_Sarcophagus.fbx": ((0, 1000), ["SM_Sarcophagus", "SM_Sarcophagus_Candles"], "base"),
    # vision-v1 (dream): jelly board tile, sky clouds, floating islands
    "SM_Tile_Soft.fbx": ((300, 600), ["SM_Tile_Soft"], "centre"),
    "SM_Cloud_01.fbx": ((400, 1500), ["SM_Cloud_01"], "centre"),
    "SM_Cloud_02.fbx": ((400, 1500), ["SM_Cloud_02"], "centre"),
    "SM_Cloud_03.fbx": ((400, 1500), ["SM_Cloud_03"], "centre"),
    "SM_Cloud_04.fbx": ((400, 1500), ["SM_Cloud_04"], "centre"),
    "SM_Island_01.fbx": ((400, 1500), ["SM_Island_01"], "centre"),
    "SM_Island_02.fbx": ((400, 1500), ["SM_Island_02"], "centre"),
    "SM_Island_03.fbx": ((400, 1500), ["SM_Island_03"], "centre"),
    # level map
    "SM_LevelIsland.fbx": ((300, 1000), ["SM_LevelIsland", "SM_LevelIsland_Socket_Number", "SM_LevelIsland_Socket_Star_1", "SM_LevelIsland_Socket_Star_2", "SM_LevelIsland_Socket_Star_3"], "base"),
    "SM_LevelIsland_Boss.fbx": ((300, 1000), ["SM_LevelIsland_Boss", "SM_LevelIsland_Boss_Socket_Number", "SM_LevelIsland_Boss_Socket_Star_1", "SM_LevelIsland_Boss_Socket_Star_2", "SM_LevelIsland_Boss_Socket_Star_3"], "base"),
    "SM_LevelPath.fbx": ((10, 200), ["SM_LevelPath"], "path"),
    "SM_Star.fbx": ((20, 200), ["SM_Star"], "centre"),
    # enemies (Art/Scripts/SM_Enemy_<Name>.py): a root empty, the parts the game moves as children.
    # 1490 = the 1500-triangle board budget less the contact-shadow quad the prefab adds.
    "Enemies/SM_Enemy_Boggle.fbx": ((600, 1490), ["SM_Enemy_Boggle", "Body", "Pool", "Portal"], "cell"),
    "Enemies/SM_Enemy_Quickling.fbx": ((600, 1490), ["SM_Enemy_Quickling", "Body", "Dagger_L", "Dagger_R",
                                                     "Wake"], "cell"),
    "Enemies/SM_Enemy_Magmin.fbx": ((600, 1490), ["SM_Enemy_Magmin", "Body", "Embers", "Burst"]
                                    + ["Flame_%d" % i for i in range(1, 7)], "cell"),
    "Enemies/SM_Enemy_MimicChest.fbx": ((600, 1490), ["SM_Enemy_MimicChest", "Body", "Lid", "Fangs", "Throat",
                                                      "Tendril"], "cell"),
    "Enemies/SM_Enemy_Darkling.fbx": ((600, 1490), ["SM_Enemy_Darkling", "Body", "Eyes", "Dagger"], "cell"),
    "Enemies/SM_Enemy_Gargoyle.fbx": ((600, 1490), ["SM_Enemy_Gargoyle", "Body", "Wing_L", "Wing_R", "Eyes"], "cell"),
    "Enemies/SM_Enemy_WillOWisp.fbx": ((600, 1490), ["SM_Enemy_WillOWisp", "Core", "Shell", "Face", "Wisps",
                                                     "Arcs"], "hover"),
}
ENEMIES = [f for f in EXPECT if f.startswith("Enemies/")]
# Files that must carry baked ambient occlusion in a vertex colour (RGB = AO, linear).
AO_FILES = {"SM_Knight.fbx", "SM_Knight_Hero.fbx", "SM_Tile_Soft.fbx", "SM_Tile_Mimic.fbx", "SM_Tile_Mimic_Dream_Eyelid.fbx",
            "SM_Tile_Mimic_Dream_Maw.fbx", "SM_Island_01.fbx", "SM_Island_02.fbx", "SM_Island_03.fbx",
            "SM_Cloud_01.fbx", "SM_Cloud_02.fbx", "SM_Cloud_03.fbx", "SM_Cloud_04.fbx",
            "SM_LevelIsland.fbx", "SM_LevelIsland_Boss.fbx", "SM_LevelPath.fbx", "SM_Star.fbx", *ENEMIES}
# Animated files: source .blend, take, objects that must carry keys, clip length, frames to compare.
ANIMS = {
    "SM_Tile_Mimic.fbx": ("SM_Tile_Mimic.blend", "A_Mimic_Bite",
                          ["SM_Tile_Mimic_JawFar", "SM_Tile_Mimic_JawNear"],
                          0.4, (0, 4, 9, 12, 15, 24)),
    "SM_Knight.fbx": ("SM_Knight.blend", "A_Knight_Land", ["SM_Knight_Body"], 0.15, (0, 1, 2, 4, 5, 7, 9)),
}
DREAM_MIMICS = ("SM_Tile_Mimic_Dream_Eyelid", "SM_Tile_Mimic_Dream_Maw")
for name in DREAM_MIMICS:
    lids = [name + "_LidFar", name + "_LidNear"]
    EXPECT[name + ".fbx"] = ((1000, 2000), [name] + lids, "centre")
    ANIMS[name + ".fbx"] = (name + ".blend", "A_Mimic_Bite", lids, .4, range(25))
failures = []


def check(cond, msg):
    print(("  ok   " if cond else "  FAIL ") + msg)
    if not cond:
        failures.append(msg)


def clear():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.actions):
        for item in list(coll):
            coll.remove(item)


def world_points(objs):
    pts = []
    for o in objs:
        if o.type == 'MESH':
            pts.extend(o.matrix_world @ v.co for v in o.data.vertices)
    return pts


def sample_parts(names, frames, offset=0):
    """World positions of a few vertices of every mesh in `names` at the frames (+ offset)."""
    sc = bpy.context.scene
    out = {}
    for f in frames:
        sc.frame_set(f + offset)
        bpy.context.view_layer.update()
        for n in names:
            o = bpy.data.objects[n]
            if o.type != 'MESH':
                continue
            nv = len(o.data.vertices)
            for vi in (0, nv // 3, nv // 2, nv - 1):
                out[(n, f, vi)] = (o.matrix_world @ o.data.vertices[vi].co).copy()
    return out


def mesh_world(objs, role=None):
    """World-space (verts, polys) of the given objects, optionally only faces of material M_<role>."""
    verts, polys = [], []
    for o in objs:
        me, mw = o.data, o.matrix_world
        base = len(verts)
        verts.extend(mw @ v.co for v in me.vertices)
        for p in me.polygons:
            mat = o.material_slots[p.material_index].material if o.material_slots else None
            if role is None or (mat and mat.name == "M_" + role):
                polys.append([base + i for i in p.vertices])
    return verts, polys


def closed_shells(verts, polys):
    """Connected pieces of the mesh whose every edge has exactly two faces."""
    parent = list(range(len(verts)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for poly in polys:
        for i in poly[1:]:
            parent[find(i)] = find(poly[0])
    groups = {}
    for poly in polys:
        groups.setdefault(find(poly[0]), []).append(poly)
    out = []
    for g in groups.values():
        edges = {}
        for poly in g:
            for a, b in zip(poly, poly[1:] + poly[:1]):
                k = (min(a, b), max(a, b))
                edges[k] = edges.get(k, 0) + 1
        if all(c == 2 for c in edges.values()):
            out.append(BVHTree.FromPolygons(verts, g))
    return out


_RAYS = (Vector((0.123, 0.457, 0.88)).normalized(), Vector((-0.61, 0.21, -0.76)).normalized())


def _inside(bvh, p):
    for d in _RAYS:
        hits, origin = 0, p.copy()
        for _ in range(64):
            loc, _, _, _ = bvh.ray_cast(origin, d)
            if loc is None:
                break
            hits += 1
            origin = loc + d * 1e-5
        if hits % 2 == 0:
            return False
    return True


def deepest(points, solid_objs):
    """Deepest penetration (metres, as a negative number) of points into the closed shells
    of solid_objs; 0 if no point is inside."""
    verts, polys = mesh_world(solid_objs)
    worst = 0.0
    for bvh in closed_shells(verts, polys):
        for p in points:
            if _inside(bvh, p):
                worst = min(worst, -bvh.find_nearest(p)[3])
    return worst


def tile_profile(objs):
    pts = world_points(objs)
    top = max(p.z for p in pts)
    edge = max((p.z for p in pts if max(abs(p.x), abs(p.y)) > 0.4995), default=0.0)
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), top))
    return top, edge, lo, hi


def mimic_design_checks():
    """Closed mimic = plain plate (same height/edge as SM_Tile_Rune's plate); no interpenetration."""
    print("\nSM_Tile_Mimic.blend: disguise and collisions")
    bpy.ops.wm.open_mainfile(filepath=os.path.join(H.SOURCE_DIR, "SM_Tile_Rune.blend"))
    plate = bpy.data.objects["SM_Tile_Rune"]
    glyph = bpy.data.objects["SM_Tile_Rune_Glyph"]
    r_top, r_edge, _, _ = tile_profile([plate])
    g_top = max(p.z for p in world_points([glyph]))

    bpy.ops.wm.open_mainfile(filepath=os.path.join(H.SOURCE_DIR, "SM_Tile_Mimic.blend"))
    sc = bpy.context.scene
    O = bpy.data.objects
    base, far, near = O["SM_Tile_Mimic"], O["SM_Tile_Mimic_JawFar"], O["SM_Tile_Mimic_JawNear"]
    parts = [base, far, near]
    eye_verts, eye_polys = mesh_world([base], "Eye")
    eye_top = max(eye_verts[i].z for poly in eye_polys for i in poly)
    check(eye_polys and eye_top < 0.22 - 0.02,
          "the single amber eye sits inside the throat, under the closed jaws (top %.3f m)" % eye_top)
    for f in (sc.frame_start, sc.frame_end):
        sc.frame_set(f)
        bpy.context.view_layer.update()
        top, edge, lo, hi = tile_profile(parts)
        check(abs(top - r_top) < 1e-4,
              "closed (frame %d): top %.4f m = rune plate top %.4f m (glyph rises to %.3f)"
              % (f, top, r_top, g_top))
        check(abs(edge - r_edge) < 0.004,
              "closed (frame %d): outer bevel edge %.4f m vs rune plate %.4f m" % (f, edge, r_edge))
        check((hi.x - lo.x) <= 1.0 + 1e-4 and (hi.y - lo.y) <= 1.0 + 1e-4 and abs(lo.z) < 1e-4,
              "closed (frame %d): stays inside the 1 x 1 x 0.3 m tile" % f)
    raised = []
    for f in range(sc.frame_start + 1, sc.frame_end):
        sc.frame_set(f)
        bpy.context.view_layer.update()
        if max(p.z for p in world_points(parts)) > r_top + 1e-3:
            raised.append(f)
    check(raised and min(raised) == 1, "jaws rise above the plate only while open (frames %d-%d)"
          % (min(raised), max(raised)) if raised else "jaws never open")

    pairs = [("teeth vs frame/throat/eye", (far, near), "Teeth", [base]),
             ("gums vs frame/throat/eye", (far, near), "Flesh", [base]),
             ("far teeth vs near jaw", (far,), "Teeth", [near]),
             ("near teeth vs far jaw", (near,), "Teeth", [far])]
    worst = {name: (0.0, None) for name, *_ in pairs}
    for f in range(sc.frame_start, sc.frame_end + 1):
        sc.frame_set(f)
        bpy.context.view_layer.update()
        for name, movers, role, solid in pairs:
            verts, polys = mesh_world(movers, role)
            pts = [verts[i] for i in {i for poly in polys for i in poly}]
            d = deepest(pts, solid)
            if d < worst[name][0]:
                worst[name] = (d, f)
    for name, (d, f) in worst.items():
        check(d > -0.002, "%s: %s" % (name, "no overlap in frames 0-24" if f is None
                                      else "deepest overlap %.1f mm (frame %d)" % (-d * 1000, f)))


def game_view_surface():
    """Sample the first visible FBX surface in the orthographic 60-degree game view."""
    scene = bpy.context.scene
    dg = bpy.context.evaluated_depsgraph_get()
    back = Vector((0, .5, math.sqrt(.75)))
    up = Vector((0, -back.z, back.y))
    hits = []
    for iy in range(-24, 25):
        for ix in range(-22, 23):
            origin = Vector((ix*.025, 0, .15)) + up*(iy*.025) + 2*back
            hit, pos, _, face, obj, _ = scene.ray_cast(dg, origin, -back)
            if hit:
                mat = obj.material_slots[obj.data.polygons[face].material_index].material
                hits.append(((origin-pos).length, mat.name, obj.name))
            else:
                hits.append((0., None, None))
    return hits


def hero_poses():
    """Sample both actions explicitly: an FBX import activates only one of the takes."""
    body = bpy.data.objects["SM_Knight_Hero_Body"]
    check(body.parent.animation_data is None, "Hero root has no animation")
    check(all(p.use_smooth for p in body.data.polygons), "Hero has smooth normals")
    takes = {a.name.split("|")[-1]: a for a in bpy.data.actions}
    lengths = {"A_Knight_Hop": 36, "A_Knight_Settle": 48}
    check(set(takes) == set(lengths), "Hero takes %s" % list(takes))
    poses = {}
    for take, frames in lengths.items():
        action = takes[take]
        start, end = action.frame_range
        check(abs(end-start-frames) < .001, "%s: %d frames at 60 fps" % (take, frames))
        body.animation_data.action = action
        body.animation_data.action_slot = action.slots[0]
        poses[take] = sample_parts([body.name], range(frames+1), round(start))
    return poses


def main():
    mimic_design_checks()
    bpy.ops.wm.open_mainfile(filepath=os.path.join(H.SOURCE_DIR, "SM_Knight_Hero.blend"))
    hero = hero_poses()
    references = {}  # reference poses from the source files
    for fname, (blend, _, _, _, frames) in ANIMS.items():
        bpy.ops.wm.open_mainfile(filepath=os.path.join(H.SOURCE_DIR, blend))
        references[fname] = sample_parts(EXPECT[fname][1], frames)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    soft_view = None
    for fname, (budget, names, pivot) in EXPECT.items():
        print("\n" + fname)
        path = os.path.join(H.MODELS_DIR, fname)
        check(os.path.isfile(path), "file exists")
        if not os.path.isfile(path):
            continue
        clear()
        sc = bpy.context.scene
        sc.render.fps = 60
        animated = fname in ANIMS
        # Exports bake the axis conversion into the data, so importing the same way must give
        # identity root transforms (what Unity will see).
        bpy.ops.import_scene.fbx(filepath=path, axis_forward='-Z', axis_up='Y', use_anim=True,
                                 bake_space_transform=True)
        objs = list(bpy.context.scene.objects)
        got = sorted(o.name for o in objs)
        check(got == sorted(names), "objects %s" % got)
        roots = [o for o in objs if o.parent is None]
        check(len(roots) == 1 and roots[0].name == names[0], "single root %s" % names[0])
        tris = H.tri_count(objs)
        check(budget[0] <= tris <= budget[1], "%d tris within %s" % (tris, budget))
        mats = sorted({s.material.name for o in objs if o.type == 'MESH'
                       for s in o.material_slots if s.material})
        check(all(m.startswith("M_") for m in mats), "role materials %s" % mats)

        sc.frame_set(0)
        bpy.context.view_layer.update()
        pts = world_points(objs)
        lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
        hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
        size = hi - lo
        print("       bounds x[%.3f, %.3f] y[%.3f, %.3f] z[%.3f, %.3f]" % (lo.x, hi.x, lo.y, hi.y, lo.z, hi.z))
        if pivot == "deck":  # bridge edge: z = 0 is the tile base, the rock hangs below it
            deck = [p for p in pts if abs(p.x) < 0.45 and -0.3 < p.y < -0.2]
            check(abs(max(p.z for p in deck) - H.TILE_H) < 0.003,
                  "deck top flush with the tiles (%.3f m)" % max(p.z for p in deck))
            check(lo.z < -1.0, "drop hangs below the deck (to %.2f m)" % lo.z)
            check(abs(lo.x + hi.x) < 0.02, "centred in X")
        elif pivot == "hover":  # floats over its cell: nothing under it, the root still on the floor
            check(lo.z > .25, "hovers, nothing under it (lowest point %.3f m)" % lo.z)
            check(roots[0].matrix_world.translation.length < 1e-4, "root pivot on the floor centre")
        else:
            check(abs(lo.z) < 1e-3, "pivot at the bottom (min z = %.4f)" % lo.z)
        if pivot == "centre":
            check(abs(lo.x + hi.x) < 0.02, "centred in X")
            check(abs(lo.y + hi.y) < 0.02, "centred in Y")
        elif pivot == "base":  # centred on the footprint at the bottom (the top may overhang)
            foot = [p for p in pts if p.z < 0.01]
            cx = (min(p.x for p in foot) + max(p.x for p in foot)) / 2
            cy = (min(p.y for p in foot) + max(p.y for p in foot)) / 2
            check(abs(cx) < 0.005 and abs(cy) < 0.005, "pivot at the centre of the base (%.4f, %.4f)" % (cx, cy))
        elif pivot == "path":  # path segment: pivot at its start, 1 m toward -Y (Unity +Z)
            check(abs(lo.x + hi.x) < 0.02, "centred in X")
            check(abs(hi.y) < 1e-3 and abs(lo.y + 1.0) < 1e-3, "runs from y = 0 to -1 m (%.3f..%.3f)" % (lo.y, hi.y))
        elif pivot in ("cell", "hover"):  # enemy: anything may stick out to one side, but not off the cell
            reach = max(abs(lo.x), abs(hi.x), abs(lo.y), abs(hi.y))
            check(reach <= .5 + 1e-3, "inside its 1 x 1 m cell (reach %.3f m)" % reach)
        elif pivot == "wall":
            check(abs(lo.x + hi.x) < 0.02, "centred in X")
            check(abs(hi.y) < 1e-3, "back of the mounting plate on y = 0 (wall plane)")
        if fname.startswith("SM_LevelIsland"):
            sockets = sorted((o for o in objs if "_Socket_Star_" in o.name), key=lambda o: o.name)
            xs = [o.matrix_world.translation.x for o in sockets]
            check(len(xs) == 3 and xs[0] > xs[1] > xs[2],
                  "star sockets 1-2-3 run left to right as the game camera sees them (+X is left)")
        if fname in ("SM_Knight.fbx", "SM_Knight_Hero.fbx"):
            check(abs(hi.z - 1.24) < 0.03, "height %.3f m (1.24 agreed)" % hi.z)
            check(hi.y > 0 > lo.y and abs(lo.y) > abs(hi.y) - 0.1,
                  "head toward -Y (front y=%.3f, back y=%.3f)" % (lo.y, hi.y))
        if fname == "SM_Knight_Hero.fbx":
            check(mats == ["M_Knight_Accent", "M_Knight_Body"], "Hero ivory and gold")
            for take, poses in hero_poses().items():
                error = max((pos - hero[take][k]).length for k, pos in poses.items())
                check(error < .001, "%s poses match source (max error %.5f m)" % (take, error))
        if fname.startswith("SM_Tile"):
            check(abs(size.x - 1) < 1e-3 and abs(size.y - 1) < 1e-3, "1 x 1 m footprint")
            check(abs(hi.z - H.TILE_H) < 0.03, "top at %.3f m (tile height 0.3)" % hi.z)

        if fname == "SM_Tile_Soft.fbx":
            soft_view = game_view_surface()
        if fname.startswith("SM_Island_"):
            check(size.x >= 2 * size.z, "broad, low plateau including the grove")
            lawn = [f for f in objs[0].data.polygons
                    if objs[0].material_slots[f.material_index].material.name == "M_IslandTop"]
            check(lawn and sum(f.area for f in lawn if f.normal.z > .98) > .3*size.x*size.y,
                  "substantial level garden surface")
        if fname in AO_FILES:
            meshes = [o for o in objs if o.type == 'MESH']
            with_ao = [o for o in meshes if len(o.data.color_attributes)]
            # color_srgb = the raw values stored in the file (Blender's importer assumes FBX colours
            # are sRGB and converts them; Unity reads them raw, which is what the export intends)
            vals = [d.color_srgb[0] for o in with_ao for d in o.data.color_attributes[0].data]
            check(len(with_ao) == len(meshes) and vals and 0.0 < min(vals) < 0.97 and max(vals) <= 1.0001,
                  "baked AO in vertex colours (%d/%d meshes, AO %.2f..%.2f)"
                  % (len(with_ao), len(meshes), min(vals) if vals else -1, max(vals) if vals else -1))
        root = roots[0]
        ident = (root.rotation_euler.to_quaternion().angle < 1e-4 and
                 (root.scale - Vector((1, 1, 1))).length < 1e-4)
        check(ident, "root has identity rotation/scale (rot %s, scale %s)"
              % (tuple(round(math.degrees(a), 2) for a in root.rotation_euler), tuple(root.scale)))
        if animated:
            _, take, keyed, length, frames = ANIMS[fname]
            animated_objs = [o for o in objs if o.animation_data and o.animation_data.action]
            acts = [o.animation_data.action for o in animated_objs]
            check(sorted(o.name for o in animated_objs) == sorted(keyed),
                  "keys only on %s, root untouched: %s" % (keyed, [a.name for a in acts]))
            check(acts and all(a.name.endswith("|" + take) for a in acts), "take named " + take)
            start = min(a.frame_range[0] for a in acts)   # the importer starts takes at frame 1
            end = max(a.frame_range[1] for a in acts)
            check(abs((end - start) / 60.0 - length) < 1e-3, "clip length %.3f s" % ((end - start) / 60.0))
            imported = sample_parts(names, frames, offset=int(round(start)))
            if names[0] in DREAM_MIMICS:
                for frame in (0, 24):
                    sc.frame_set(round(start) + frame)
                    closed = game_view_surface()
                    check(all(abs(a[0]-b[0]) < .0001 and a[1] == b[1]
                              for a,b in zip(closed, soft_view)), f"frame {frame}: disguise matches SM_Tile_Soft")
                sc.frame_set(round(start) + 10)
                visible = game_view_surface()
                check(sum(mat == "M_Eye" for _,mat,_ in visible) >= 12, "amber iris visible at 60 degrees")
                if names[0].endswith("Maw"):
                    check(sum(mat == "M_Knight_Accent" and obj in keyed for _,mat,obj in visible) >= 8,
                          "gold teeth visible at 60 degrees")
            ref = references[fname]
            err = max((imported[k] - ref[k]).length for k in ref)
            check(err < 1e-3, "animated poses match the .blend (max error %.5f m)" % err)

    print("\n%d failure(s)" % len(failures))
    sys.exit(1 if failures else 0)


main()
