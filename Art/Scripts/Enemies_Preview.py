"""
Enemies_Preview: the seven enemies side by side on a row of board cells, seen by the game
camera (51 degrees, orthographic so every cell reads the same). Preview only: it appends
the objects from Art/Source/SM_Enemy_<Name>.blend (run the enemy scripts first).

  blender -b --factory-startup -P Art/Scripts/Enemies_Preview.py

Output: Art/Source/Enemies_preview.png, bestiary order from screen-left; the mimic open as it
bites (lid at 94 degrees), Magmin's death blast hidden.
"""
import os
import runpy
import sys
from math import radians

import bpy

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import enemy_kit as K  # noqa: E402
from enemy_kit import H, Part  # noqa: E402

ROW = ("Boggle", "Quickling", "Magmin", "MimicChest", "Darkling", "Gargoyle", "WillOWisp")
NAME = "Enemies"


def board(n):
    """n cells in a row, alternating light and dark tops like the board."""
    t = Part(smooth=False)
    for i in range(n):
        x = (n // 2 - i) * 1.0
        for half, z0, z1, role in ((.5, -.10, -.016, "PreviewTile"), (.485, -.016, -.0005, "PreviewTile")):
            a = [t.vert((x + i0 * .5, j * .5, z0)) for i0, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            b = [t.vert((x + i0 * half, j * half, z1)) for i0, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            for k in range(4):
                t.face((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]), role)
            top = ("PreviewTileTop" if i % 2 else "PreviewTileLight") if z1 > -.01 else role
            t.face(b, top)
    return t.build("PreviewBoard")


def main():
    K.start("Enemies_Preview", {"PreviewTileLight": ("#66636F", .8)})
    for i, name in enumerate(ROW):
        path = os.path.join(H.SOURCE_DIR, "SM_Enemy_%s.blend" % name)
        palette = runpy.run_path(os.path.join(HERE, "SM_Enemy_%s.py" % name), run_name="poster")["PALETTE"]
        with bpy.data.libraries.load(path) as (src, dst):
            dst.objects = list(src.objects)
        root = None
        for ob in dst.objects:
            bpy.context.scene.collection.objects.link(ob)
            if ob.parent is None:
                root = ob
            if ob.name.split(".")[0] in ("Lid", "Fangs") and name == "MimicChest":
                ob.rotation_euler.x = radians(94)
            if ob.name.split(".")[0] == "Burst":
                ob.hide_render = True
            if ob.type == 'MESH':
                for mat in ob.data.materials:
                    role = mat.name[2:].split(".")[0]
                    H.show_vertex_ao(mat)
                    mat.use_backface_culling = True
                    extra = palette.get(role, ())[2:] or ({},)
                    if "alpha" in extra[0]:
                        H._principled(mat).inputs["Alpha"].default_value = extra[0]["alpha"]
                        mat.surface_render_method = 'BLENDED'
        root.location.x = (len(ROW) // 2 - i) * 1.0      # +X is screen-left: Boggle first
    board(len(ROW))
    rig, rims = K.studio()
    K.aim_camera(rig, rims, 0, 51, (0, 0, .42), 12, (3200, 760))
    rig.cam.data.type = 'ORTHO'
    rig.cam.data.ortho_scale = 7.3
    rig.cam.data.clip_end = 100
    out = H.preview_path(NAME)
    H.render_still(out)
    K.bloom(out)
    print("[enemy] poster", out)


main()
