# OV-05: original low-poly palisade segment and watchtower (own work, no third-party asset). Run:
#   blender -b --factory-startup -P tools/blender/ov05_defenses.py -- <out_dir>
# Writes OV_wall.fbx (1 m x 1 m tile) and OV_tower.fbx (2 m x 2 m footprint, ~6 m tall). +Z up in Blender, exported Y up.
# Slots: wall  Palisade: 0 wood, 1 wood_dark   Banner_Team: 0 white (the only team-coloured part)
#        tower Tower:    0 stone, 1 stone_dark, 2 wood, 3 wood_dark, 4 roof          Banner_Team: 0 white
import bpy, bmesh, math, sys, random, os
from mathutils import Vector, Matrix, Euler

out_dir = sys.argv[sys.argv.index("--") + 1]
random.seed(11)

COLORS = {"stone": (0.52, 0.50, 0.46), "stone_dark": (0.36, 0.35, 0.33), "wood": (0.55, 0.38, 0.21), "wood_dark": (0.34, 0.22, 0.13),
          "roof": (0.42, 0.18, 0.12), "wood_pale": (0.66, 0.50, 0.30), "white": (1, 1, 1)}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*COLORS[name], 1)
    return m


def new_object(name, mats):
    mesh = bpy.data.meshes.new(name)
    for m in mats: mesh.materials.append(material(m))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj, bmesh.new()


def finish(obj, bm):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data); bm.free()
    for p in obj.data.polygons: p.use_smooth = False


def tag(res, slot):
    for f in {f for v in res["verts"] for f in v.link_faces}: f.material_index = slot


def box(bm, slot, center, size, rot=(0, 0, 0)):
    m = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1))
    tag(bmesh.ops.create_cube(bm, size=1.0, matrix=m), slot)


def beam(bm, slot, a, b, thick, depth=None):
    a, b = Vector(a), Vector(b)
    d = b - a
    q = d.to_track_quat('Y', 'Z')
    m = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((thick, d.length, depth or thick, 1))
    tag(bmesh.ops.create_cube(bm, size=1.0, matrix=m), slot)


def cyl(bm, slot, center, r, length, segs=8, r2=None):
    m = Matrix.Translation(center)
    tag(bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r if r2 is None else r2, depth=length, matrix=m), slot)


def frustum(bm, slot, z0, z1, half0, half1):
    """Four-sided tapered block from half-width half0 at z0 to half1 at z1."""
    v = [bm.verts.new(p) for p in [(-half0, -half0, z0), (half0, -half0, z0), (half0, half0, z0), (-half0, half0, z0),
                                   (-half1, -half1, z1), (half1, -half1, z1), (half1, half1, z1), (-half1, half1, z1)]]
    for idx in [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]:
        bm.faces.new([v[i] for i in idx]).material_index = slot


def banner(origin, size):
    obj, bm = new_object("Banner_Team", ["white"])
    ox, oy, oz = origin
    box(bm, 0, (ox, oy, oz), size)
    finish(obj, bm)


def export(name):
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(filepath=os.path.join(out_dir, name), use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=True, axis_forward='-Z', axis_up='Y', object_types={'MESH'}, mesh_smooth_type='FACE', add_leaf_bones=False)


# ---------------------------------------------------------------- palisade tile: 3x3 pointed logs bound by two rails each way
reset()
obj, bm = new_object("Palisade", ["wood", "wood_dark"])
step = 1.0 / 3
for ix in range(3):
    for iy in range(3):
        x, y = (ix - 1) * step, (iy - 1) * step
        h = 2.05 + random.uniform(-0.12, 0.22) + (0.12 if ix == 1 else 0)
        cyl(bm, 0, (x, y, h / 2), 0.165, h, 8)                                           # log
        cyl(bm, 0, (x, y, h + 0.12), 0.165, 0.24, 8, 0.01)                               # sharpened tip
for z in (0.55, 1.35):
    box(bm, 1, (0, 0, z), (1.0, 0.07, 0.09))                                              # rail along X, bound across the front row
    box(bm, 1, (0, 0, z + 0.07), (0.07, 1.0, 0.09))                                       # rail along Z
    box(bm, 1, (0, -step, z + 0.04), (1.0, 0.06, 0.07)); box(bm, 1, (0, step, z + 0.04), (1.0, 0.06, 0.07))
    box(bm, 1, (-step, 0, z + 0.11), (0.06, 1.0, 0.07)); box(bm, 1, (step, 0, z + 0.11), (0.06, 1.0, 0.07))
finish(obj, bm)
banner((0.02, 0.0, 1.78), (0.22, 0.02, 0.2))   # rag tied to the centre log
export("OV_wall.fbx")

# ---------------------------------------------------------------- watchtower
reset()
obj, bm = new_object("Tower", ["stone", "stone_dark", "wood", "wood_dark", "roof"])
B = 0.85                                                     # base half-width (footprint is 2 m, keep the base inside it)
frustum(bm, 0, 0.0, 1.7, B, 0.72)                           # tapered stone plinth
for k in range(4):                                           # darker string courses
    z = 0.35 + k * 0.38
    h = B + (0.72 - B) * (z / 1.7)
    box(bm, 1, (0, 0, z), (2 * h + 0.04, 2 * h + 0.04, 0.05))
box(bm, 1, (0, -B + 0.1, 0.5), (0.5, 0.1, 0.95))             # arched door block
box(bm, 3, (0, -B + 0.045, 0.45), (0.34, 0.05, 0.8))
# timber frame: four tilted legs rising from the plinth to the deck
for sx in (-1, 1):
    for sy in (-1, 1):
        beam(bm, 2, (sx * 0.62, sy * 0.62, 1.6), (sx * 0.78, sy * 0.78, 3.5), 0.16, 0.16)
for z in (2.3, 3.0):                                         # cross braces
    for sgn in (-1, 1):
        w = 0.62 + (0.78 - 0.62) * ((z - 1.6) / 1.9)
        beam(bm, 3, (-w, sgn * w, z), (w, sgn * w, z), 0.08, 0.08)
        beam(bm, 3, (sgn * w, -w, z), (sgn * w, w, z), 0.08, 0.08)
beam(bm, 3, (-0.7, -0.68, 1.75), (0.7, -0.76, 3.0), 0.07, 0.07)   # diagonal brace on the front
beam(bm, 3, (0.7, -0.68, 1.75), (-0.7, -0.76, 3.0), 0.07, 0.07)
# deck and parapet
box(bm, 2, (0, 0, 3.55), (2.0, 2.0, 0.14))
box(bm, 3, (0, 0, 3.45), (1.84, 1.84, 0.08))
for sx in (-1, 1):
    for sy in (-1, 1):
        box(bm, 3, (sx * 0.93, sy * 0.93, 4.1), (0.14, 0.14, 1.1))                # corner uprights
for side, (axis, sgn) in enumerate([(0, -1), (0, 1), (1, -1), (1, 1)]):
    for i in range(5):                                                           # parapet boards with arrow slits (gap in the middle one)
        t = -0.8 + i * 0.4
        if i == 2: continue
        pos = (t, sgn * 0.95, 3.95) if axis == 0 else (sgn * 0.95, t, 3.95)
        size = (0.34, 0.06, 0.62) if axis == 0 else (0.06, 0.34, 0.62)
        box(bm, 2, pos, size)
# roof on four posts: two sloped planes and a ridge beam
for sx in (-1, 1):
    for sy in (-1, 1):
        beam(bm, 3, (sx * 0.84, sy * 0.84, 4.6), (sx * 0.84, sy * 0.84, 5.45), 0.12, 0.12)
for sgn in (-1, 1):
    beam(bm, 4, (0, sgn * 1.04, 5.2), (0, sgn * 0.05, 6.0), 2.1, 0.09)
box(bm, 3, (0, 0, 6.0), (2.1, 0.12, 0.12))
for sgn in (-1, 1):
    box(bm, 3, (sgn * 1.0, 0, 5.62), (0.1, 1.9, 0.1))                    # gable fascia
# ladder on one side
for sx in (-1, 1):
    beam(bm, 3, (sx * 0.16 - 0.0, -0.98, 0.2), (sx * 0.16, -0.82, 3.5), 0.05, 0.05)
for i in range(9):
    z = 0.35 + i * 0.36
    y = -0.98 + (z - 0.2) / 3.3 * 0.16
    box(bm, 3, (0, y, z), (0.4, 0.05, 0.05))
beam(bm, 3, (0.93, -0.93, 4.6), (0.93, -0.93, 5.9), 0.05, 0.05)                   # pole of the team pennant, front-right deck corner
finish(obj, bm)
banner((0.7, -0.93, 5.6), (0.42, 0.03, 0.34))
export("OV_tower.fbx")
print("defenses exported", out_dir)
