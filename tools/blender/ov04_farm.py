# OV-04: original low-poly farm plot (own work, no third-party asset). Run:
#   blender -b --factory-startup -P tools/blender/ov04_farm.py -- <farm.fbx>
# 3 m x 3 m field, +Y = back. Objects: Field (soil, furrows, crops, fence, hay, bucket) and Scarecrow, Banner_Team (the only team-coloured part).
# Field slots: 0 soil, 1 furrow, 2 wheat, 3 wheat_green, 4 wood, 5 wood_dark, 6 straw. Scarecrow slots: 0 wood, 1 wood_dark, 2 straw. Banner_Team slot 0.
import bpy, bmesh, math, sys, random
from mathutils import Vector, Matrix, Euler

out = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
random.seed(7)

COLORS = {"soil": (0.30, 0.20, 0.12), "furrow": (0.40, 0.28, 0.17), "wheat": (0.83, 0.68, 0.27), "wheat_green": (0.52, 0.62, 0.22),
          "wood": (0.55, 0.38, 0.21), "wood_dark": (0.34, 0.22, 0.13), "straw": (0.78, 0.65, 0.33), "white": (1, 1, 1)}
SLOTS = ["soil", "furrow", "wheat", "wheat_green", "wood", "wood_dark", "straw"]

def material(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*COLORS[name], 1)
    return m


def new_object(name, mats, origin=(0, 0, 0)):
    mesh = bpy.data.meshes.new(name)
    for m in mats: mesh.materials.append(material(m))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = origin
    return obj, bmesh.new()


def finish(obj, bm):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data); bm.free()
    for p in obj.data.polygons: p.use_smooth = False


def box(bm, slot, center, size, rot=(0, 0, 0)):
    m = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    for f in {f for v in res["verts"] for f in v.link_faces}: f.material_index = slot


def beam(bm, slot, a, b, thick, depth=None):
    a, b = Vector(a), Vector(b)
    d = b - a
    q = d.to_track_quat('Y', 'Z')
    m = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((thick, d.length, depth or thick, 1))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    for f in {f for v in res["verts"] for f in v.link_faces}: f.material_index = slot


def cyl(bm, slot, center, r, length, axis='X', segs=8, r2=None):
    rot = {'X': Euler((0, math.radians(90), 0)), 'Y': Euler((math.radians(90), 0, 0)), 'Z': Euler((0, 0, 0))}[axis]
    m = Matrix.Translation(center) @ rot.to_matrix().to_4x4()
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r if r2 is None else r2, depth=length, matrix=m)
    for f in {f for v in res["verts"] for f in v.link_faces}: f.material_index = slot



HALF = 1.5
# ---------------------------------------------------------------- field
obj, bm = new_object("Field", SLOTS)
box(bm, 0, (0, 0, 0.04), (3.0, 3.0, 0.08))                                       # soil slab
rows = [-1.0, -0.5, 0.0, 0.5, 1.0]
for ry in rows:
    box(bm, 1, (0, ry, 0.11), (2.5, 0.26, 0.06))                                  # raised furrow ridge
    for i in range(12):
        x = -1.1 + i * 0.2 + random.uniform(-0.03, 0.03)
        for k in range(3):
            ox, oy = random.uniform(-0.04, 0.04), random.uniform(-0.07, 0.07)
            h = random.uniform(0.34, 0.5)
            slot = 2 if (i + int(ry * 2)) % 4 else 3                               # ripe gold stalks with the odd green one
            cyl(bm, slot, (x + ox, ry + oy, 0.14 + h / 2), 0.022, h, 'Z', 4, 0.008)
            cyl(bm, slot, (x + ox, ry + oy, 0.14 + h + 0.03), 0.026, 0.07, 'Z', 4, 0.004) # ear
# fence: posts at the corners and midpoints, two rails; a gap in the front
posts = [(-HALF, -HALF), (-0.5, -HALF), (0.5, -HALF), (HALF, -HALF), (HALF, -0.5), (HALF, 0.5), (HALF, HALF), (0.5, HALF), (-0.5, HALF), (-HALF, HALF), (-HALF, 0.5), (-HALF, -0.5)]
for px, py in posts:
    box(bm, 4, (px, py, 0.31), (0.09, 0.09, 0.46))
def rail(a, b):
    for z in (0.24, 0.42):
        beam(bm, 5, (a[0], a[1], z), (b[0], b[1], z), 0.045, 0.04)
rail((-HALF, HALF), (HALF, HALF)); rail((-HALF, -HALF), (-HALF, HALF)); rail((HALF, -HALF), (HALF, HALF))
rail((-HALF, -HALF), (-0.5, -HALF)); rail((0.5, -HALF), (HALF, -HALF))
cyl(bm, 6, (1.05, 1.05, 0.3), 0.26, 0.55, 'X', 8)                                  # hay bale
cyl(bm, 6, (1.05, 1.05, 0.3), 0.27, 0.04, 'X', 8)
for off in (-0.15, 0.15):
    cyl(bm, 5, (1.05 + off, 1.05, 0.3), 0.275, 0.025, 'X', 8)                      # twine
cyl(bm, 5, (-1.12, -1.12, 0.18), 0.12, 0.2, 'Z', 8, 0.1)                           # water bucket
cyl(bm, 4, (-1.12, -1.12, 0.29), 0.1, 0.03, 'Z', 8)
box(bm, 5, (-0.82, -1.12, 0.1), (0.04, 0.5, 0.04), (0, 0, math.radians(20)))     # handle of a hoe lying on the ground
box(bm, 5, (-0.78, -0.88, 0.1), (0.2, 0.05, 0.03))
finish(obj, bm)

# ---------------------------------------------------------------- scarecrow (slots: 0 wood, 1 wood_dark, 2 straw)
obj, bm = new_object("Scarecrow", ["wood", "wood_dark", "straw"])
sx, sy = -0.95, 1.05
beam(bm, 0, (sx, sy, 0.08), (sx, sy, 1.35), 0.07, 0.07)                           # post
beam(bm, 0, (sx - 0.5, sy, 1.02), (sx + 0.5, sy, 1.02), 0.05, 0.05)               # arms
box(bm, 2, (sx, sy, 0.9), (0.26, 0.17, 0.5))                                        # straw body
cyl(bm, 2, (sx, sy, 1.33), 0.14, 0.24, 'Z', 6)                                      # sack head
cyl(bm, 1, (sx, sy, 1.47), 0.26, 0.03, 'Z', 8)                                      # hat brim
cyl(bm, 1, (sx, sy, 1.57), 0.13, 0.2, 'Z', 8, 0.05)                                 # hat crown
for side in (-1, 1):
    for k in range(3):
        beam(bm, 2, (sx + side * 0.5, sy, 1.02), (sx + side * (0.58 + 0.03 * k), sy + random.uniform(-0.04, 0.04), 0.92 - 0.04 * k), 0.025, 0.02)  # straw tufts at the hands
finish(obj, bm)
obj, bm = new_object("Banner_Team", ["white"])
box(bm, 0, (sx + 0.32, sy - 0.04, 0.9), (0.30, 0.02, 0.34))                         # cloth hanging from the arm
box(bm, 0, (sx + 0.32, sy - 0.04, 0.72), (0.18, 0.02, 0.1))
finish(obj, bm)

bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, axis_forward='-Z', axis_up='Y', object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False)
print("farm exported", out)
