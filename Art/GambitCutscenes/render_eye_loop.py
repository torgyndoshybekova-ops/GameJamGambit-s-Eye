import bpy, math, sys
from mathutils import Matrix, Vector
out = sys.argv[sys.argv.index("--")+1]
N = 48
sc = bpy.context.scene
sc.render.resolution_x = sc.render.resolution_y = 256
sc.render.resolution_percentage = 100
sc.render.film_transparent = True
sc.render.image_settings.file_format = 'PNG'
sc.render.image_settings.color_mode = 'RGBA'
try: sc.eevee.taa_render_samples = 24
except Exception: pass
# no keyed animation: we drive everything by hand
for o in bpy.data.objects:
    if o.animation_data: o.animation_data.action = None
rings = sorted([o for o in bpy.data.objects if o.name.startswith("Ring ")], key=lambda o: o.name)
base = {o.name: o.matrix_world.copy() for o in rings}
plasmas = {"calm": "Eye | plasma", "read": "Eye_Read | plasma", "cracked": "Eye_Cracked | plasma"}
pupil = bpy.data.objects["Pupil"]; pupil_s = pupil.scale.copy()
iris = bpy.data.objects["Iris"]; iris_s = iris.scale.copy()
# each ring tumbles about a diameter in its own plane; 180 or 360 degrees per loop keeps the loop seamless
turns = [1, -1, 2, -1, 1, -2, 1]
axis_angle = [0.3, 1.2, 2.0, 0.7, 2.6, 1.6, 0.0]
for variant, pname in plasmas.items():
    for o in plasmas.values():
        ob = bpy.data.objects[o]; ob.hide_render = (o != pname); ob.hide_viewport = (o != pname)
    for f in range(N):
        t = f / N
        for i, r in enumerate(rings):
            m = base[r.name]
            loc, rot, scl = m.decompose()
            a = axis_angle[i]
            local_axis = Vector((math.cos(a), 0.0, math.sin(a)))  # in the ring's plane (ring axis is local Y)
            world_axis = (rot.to_matrix() @ local_axis).normalized()
            spin = Matrix.Rotation(math.pi * turns[i] * t, 4, world_axis)
            r.matrix_world = Matrix.Translation(loc) @ spin @ rot.to_matrix().to_4x4() @ Matrix.Diagonal(scl.to_4d())
        pulse = math.sin(2 * math.pi * t)
        pupil.scale = (pupil_s.x * (1 + .18 * pulse), pupil_s.y, pupil_s.z * (1 + .03 * pulse))
        iris.scale = (iris_s.x * (1 + .015 * pulse), iris_s.y, iris_s.z * (1 + .015 * pulse))
        sc.render.filepath = f"{out}/{variant}_{f:02d}.png"
        bpy.ops.render.render(write_still=True)
print("DONE", out)
