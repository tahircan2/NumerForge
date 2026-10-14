# OV-01: KayKit home_B -> realistic proportions + earthy atlas (CC0 source). Run:
#   blender -b --factory-startup -P tools/blender/ov01_house.py -- <home_B.fbx> <hexagons_medieval.png> <out.fbx> <out_atlas.png>
import bpy, sys, numpy as np, colorsys
src, atlas_in, fbx_out, atlas_out = sys.argv[sys.argv.index("--")+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
o = next(x for x in bpy.data.objects if x.type == 'MESH')
o.name = o.data.name = "OV_home_B"
# Realistic proportions: a lower stone plinth, a broader and deeper body (KayKit's is narrow and tall).
base = 0.22
for v in o.data.vertices:
    w = o.matrix_world @ v.co
    w.z = w.z * 0.45 if w.z < base else w.z - base * 0.55
    w.x *= 1.25; w.y *= 1.1; w.z *= 1.05
    v.co = o.matrix_world.inverted() @ w
bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
bpy.ops.export_scene.fbx(filepath=fbx_out, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False, axis_forward='-Z', axis_up='Y',
                         object_types={'MESH'}, mesh_smooth_type='FACE', add_leaf_bones=False)

# Atlas: AoE-style earthy palette; team colour leaves the roof (it goes on banners).
img = bpy.data.images.load(atlas_in)
w, h = img.size
px = np.array(img.pixels[:]).reshape(-1, 4)
out = px.copy()
for i, (r, g, b, a) in enumerate(px):
    hh, s, v = colorsys.rgb_to_hsv(r, g, b)
    deg = hh * 360
    if v < 0.12: continue
    if s < 0.22:                                   # stone / plaster
        if v >= 0.6: rgb = colorsys.hsv_to_rgb(40/360, 0.13, min(v, 0.86))      # lime plaster
        else: rgb = colorsys.hsv_to_rgb(30/360, 0.10, v * 0.82)                  # weathered stone
    elif 8 <= deg <= 50 and s < 0.7 and v < 0.75:  # timber
        rgb = colorsys.hsv_to_rgb(28/360, 0.50, 0.30 + v * 0.25)
    elif s >= 0.5:                                  # roofs (team blue/red, terracotta)
        rgb = colorsys.hsv_to_rgb(16/360, 0.58, 0.42 + v * 0.22)                 # aged clay tile
    else:
        rgb = colorsys.hsv_to_rgb(hh, s * 0.6, v * 0.85)
    out[i, :3] = rgb
img2 = bpy.data.images.new("ov", w, h, alpha=True)
img2.pixels = out.ravel().tolist()
img2.filepath_raw = atlas_out; img2.file_format = 'PNG'; img2.save()
print("DONE", tuple(round(d, 2) for d in o.dimensions))
