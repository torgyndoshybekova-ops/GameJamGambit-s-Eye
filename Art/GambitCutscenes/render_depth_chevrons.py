# Depth-meter emblem: three bronze chevrons sliding down in a seamless 32-frame loop, rendered with EEVEE
# on a transparent film. Run: blender -b --factory-startup --python render_depth_chevrons.py -- OUT_DIR
import bpy, math, sys
out = sys.argv[sys.argv.index("--") + 1]
N, SIZE, STEP = 32, 128, 0.9
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
for engine in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
    try: sc.render.engine = engine; break
    except TypeError: pass
sc.render.resolution_x = sc.render.resolution_y = SIZE
sc.render.film_transparent = True
sc.render.image_settings.file_format = 'PNG'
sc.render.image_settings.color_mode = 'RGBA'
sc.view_settings.view_transform = 'Standard'
try: sc.eevee.taa_render_samples = 32
except Exception: pass

def material(i):
    m = bpy.data.materials.new(f"Bronze {i}")
    m.use_nodes = True
    p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (.42, .2, .07, 1)
    p.inputs["Metallic"].default_value = .9
    p.inputs["Roughness"].default_value = .32
    p.inputs["Emission Color"].default_value = (1, .42, .1, 1)
    return m, p

chevrons = []
for i in range(4):
    bpy.ops.object.empty_add(location=(0, 0, 0))
    root = bpy.context.object
    m, p = material(i)
    for side in (-1, 1):
        bpy.ops.mesh.primitive_cube_add(size=1)
        arm = bpy.context.object
        arm.scale = (.95, .3, .2)
        arm.location = (side * .32, 0, .3)
        arm.rotation_euler = (0, -side * math.radians(40), 0)
        bev = arm.modifiers.new("Bevel", 'BEVEL'); bev.width = .05; bev.segments = 3
        arm.data.materials.append(m)
        arm.parent = root
    chevrons.append((root, p))

bpy.ops.object.light_add(type='AREA', location=(-1.5, -3, 3)); key = bpy.context.object
key.data.energy = 140; key.data.color = (1, .75, .5); key.rotation_euler = (math.radians(55), 0, math.radians(-25))
bpy.ops.object.light_add(type='POINT', location=(1.6, -1.2, -1.4)); rim = bpy.context.object
rim.data.energy = 120; rim.data.color = (1, .4, .1)
bpy.ops.object.camera_add(location=(0, -10, 0), rotation=(math.radians(90), 0, 0)); cam = bpy.context.object
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.7
sc.camera = cam

for f in range(N):
    t = f / N
    for i, (root, p) in enumerate(chevrons):
        y = 1.35 - (i + t) * STEP          # top to bottom; one step per loop, so the loop is seamless
        root.location = (0, 0, y)
        # grow in at the top, shrink out at the bottom
        k = min(1.0, max(0.0, (1.35 - y) / STEP), max(0.0, (y + 1.35) / STEP + 0.0))
        k = max(0.0, min(1.0, k))
        root.scale = (k, k, k)
        # the lower the chevron, the hotter it glows: the shaft burns below
        heat = max(0.0, min(1.0, (1.35 - y) / 2.7))
        p.inputs["Emission Strength"].default_value = .15 + 1.6 * heat * heat
    sc.render.filepath = f"{out}/chevron_{f:02d}.png"
    bpy.ops.render.render(write_still=True)
print("DONE", out)
