"""Pack B enemies (Darkling, Gargoyle, Will-o'-Wisp) and the Gambit cutscene relics.

The enemies have their own scripts, SM_Enemy_<Name>.py (shared helpers in enemy_kit.py); this
runner builds them, then the relics (GambitEye, GambitHeart) that are still made here.

  blender -b --factory-startup -P Art/Scripts/SM_Enemy_PackB.py [-- --no-render --no-save]
"""
import bpy
from math import cos, sin, tau, pi
from mathutils import Vector
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODELS = ROOT / "Unity/Assets/_Project/Art/Models"
MATERIALS = {
    "Cloth": (0.085, 0.104, 0.17), "Hood": (0.15, 0.17, 0.23),
    "Shadow": (0.015, 0.021, 0.037), "Bone": (0.47, 0.56, 0.63),
    "Steel": (0.23, 0.38, 0.48), "Ice": (0.44, 0.79, 1.0),
    "Stone": (0.21, 0.3, 0.39), "Slate": (0.13, 0.19, 0.27),
    "Amber": (1, 0.48, 0.11), "Mist": (0.22, 0.75, 0.83),
    "Core": (0.94, 0.94, 0.62), "Bronze": (0.48, 0.3, 0.16),
    "Vermilion": (0.67, 0.15, 0.17), "Glass": (0.14, 0.36, 0.44),
}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def paint(obj, name, color):
    obj.name = name
    mat = bpy.data.materials.get(color) or bpy.data.materials.new(color)
    mat.diffuse_color = (*MATERIALS[color], 1)
    obj.data.materials.append(mat)
    # Occlusion proxy baked by height and depth in the assembled sculpt.
    ao = obj.data.color_attributes.new(name="AO", type="BYTE_COLOR", domain="POINT")
    for v in obj.data.vertices:
        world = obj.matrix_world @ v.co
        value = min(1, max(.22, .62 + .34 * world.z - .28 * max(0, world.y)))
        ao.data[v.index].color = (value, value, value, 1)
    return obj


def gem(name, center, scale, color, detail=1):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=detail, radius=1, location=center)
    obj = bpy.context.object
    obj.scale = scale
    bpy.context.view_layer.update()
    return paint(obj, name, color)


def sphere(name, center, scale, color):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=6, radius=1, location=center)
    obj = bpy.context.object
    obj.scale = scale
    bpy.context.view_layer.update()
    return paint(obj, name, color)


def link(name, start, end, r1, r2, color, sides=7):
    base, tip = Vector(start), Vector(end)
    length = (tip - base).length
    bpy.ops.mesh.primitive_cone_add(vertices=sides, radius1=r1, radius2=r2,
                                   depth=length, location=(tip + base) / 2)
    obj = bpy.context.object
    obj.rotation_euler = (tip - base).to_track_quat("Z", "Y").to_euler()
    bpy.context.view_layer.update()
    return paint(obj, name, color)


def slab(name, points, thickness, color, origin=(0, 0, 0)):
    count = len(points)
    verts = [tuple(Vector((x, y + d, z)) - Vector(origin))
             for d in (-thickness / 2, thickness / 2) for x, y, z in points]
    faces = [tuple(reversed(range(count))), tuple(range(count, count * 2))]
    faces += [(i, (i + 1) % count, (i + 1) % count + count, i + count)
              for i in range(count)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = origin
    bpy.context.view_layer.update()
    return paint(obj, name, color)


def halo(name, center, radius, width, color, count=28, aspect=1):
    mesh = bpy.data.meshes.new(name)
    points = [(cos(a) * r * aspect, y, sin(a) * r)
              for i in range(count) for a in (tau * i / count,)
              for r, y in ((radius, -.4 * width), (radius - width, -.4 * width),
                           (radius - width, .4 * width), (radius, .4 * width))]
    faces = [(4*i+j, 4*((i+1) % count)+j, 4*((i+1) % count)+(j+1) % 4, 4*i+(j+1) % 4)
             for i in range(count) for j in range(4)]
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = center
    bpy.context.view_layer.update()
    return paint(obj, name, color)


def parent(child, root):
    world = child.matrix_world.copy()
    child.parent = root
    child.matrix_world = world


def empty(name, center):
    obj = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(obj)
    obj.location = center
    bpy.context.view_layer.update()
    return obj


def finish(folder, name, blend=False, group=True):
    if group:
        root = empty(name, (0, 0, 0))
        for obj in list(bpy.context.scene.objects):
            if obj != root and obj.parent is None:
                parent(obj, root)
    path = MODELS / folder / (name + ".fbx")
    path.parent.mkdir(parents=True, exist_ok=True)
    if blend:
        source = ROOT / "Art/GambitCutscenes" / (name + ".blend")
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=str(source))
    bpy.ops.export_scene.fbx(filepath=str(path), apply_unit_scale=True, bake_anim=False,
                             axis_forward="-Z", axis_up="Y")
    tris = 0
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH":
            obj.data.calc_loop_triangles()
            tris += len(obj.data.loop_triangles)
    print(f"{name}: {tris} triangles")
    if folder == "Enemies" and tris > 1500:
        raise ValueError(f"{name} exceeds the board budget")


def eye():
    reset()
    halo("Housing", (0,0,0), .89, .164, "Slate", 44, 1.43)
    halo("Inner bronze", (0,-.095,0), .744, .055, "Bronze",40,1.48)
    gem("Sclera", (0,0,0), (1.02,.25,.628), "Stone",3)
    sphere("Iris", (0,-.245,0), (.469,.137,.456),"Vermilion")
    halo("Iris filigree", (0,-.356,0), .39,.027,"Amber",38)
    gem("Pupil", (0,-.38,0), (.074,.025,.313),"Shadow",2)
    for i in range(14):
        a = tau*i/14
        link("Copper ray", (.42*cos(a),-.349,.41*sin(a)),
             (.66*cos(a),-.235,.514*sin(a)), .009,.028,"Bronze",5)
    finish("GambitCutscenes","GambitEye",True)


def heart():
    reset()
    for i in range(7):
        radius = .74 + i*.152
        ring = halo(f"Ring_{i+1:02}", (0,0,0), radius, .059+i*.004, "Bronze",48)
        inset = halo("Ring inlay", (0,-.05,0), radius-.012, .016, "Amber",48)
        parent(inset,ring)
        for j in range(7):
            a = tau*j/7 + i*.28
            stud = gem("Runic rivet",(cos(a)*radius,-.002,sin(a)*radius),
                       (.053,.056,.053),"Slate")
            parent(stud,ring)
    lens = sphere("Lens",(0,0,0),(.61,.226,.61),"Glass")
    parent(halo("Lens bezel",(0,-.106,0),.628,.062,"Slate",48),lens)
    parent(halo("Focal aperture",(0,-.222,0),.337,.022,"Mist",40),lens)
    # Keep the named ring and lens pivots as direct children of the FBX root.
    finish("GambitCutscenes","GambitHeart",True)


PACK = ("Darkling", "Gargoyle", "WillOWisp")

if __name__ == "__main__":
    import runpy
    import sys
    sys.dont_write_bytecode = True
    for enemy in PACK:
        runpy.run_path(str(Path(__file__).resolve().parent / ("SM_Enemy_%s.py" % enemy)), run_name="__main__")
    eye()
    heart()
