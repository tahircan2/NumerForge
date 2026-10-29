# OV-41: softer, rounder rebuild of the farm, palisade, watchtower and team banner (own work). Run:
#   blender -b --factory-startup -P tools/blender/ov41_polish.py -- <out_dir>
# Same file names, object names and material slots as ov04/ov05 (FarmArtBuilder / DefenseArtBuilder need no change); adds OV_banner.fbx.
# Look: smooth-shaded organic parts (wheat tufts, cloth, bales, logs), bevelled hard parts, small irregularities from a fixed seed.
import bpy, bmesh, math, sys, random, os
from mathutils import Vector, Matrix, Euler

out_dir = sys.argv[sys.argv.index("--") + 1]

COLORS = {"stone": (0.55, 0.53, 0.49), "stone_dark": (0.38, 0.37, 0.35), "wood": (0.55, 0.38, 0.21), "wood_dark": (0.34, 0.22, 0.13),
          "roof": (0.42, 0.18, 0.12), "wood_pale": (0.66, 0.50, 0.30), "white": (1, 1, 1), "soil": (0.30, 0.20, 0.12), "furrow": (0.40, 0.28, 0.17),
          "wheat": (0.83, 0.68, 0.27), "wheat_green": (0.52, 0.62, 0.22), "straw": (0.78, 0.65, 0.33), "rope": (0.62, 0.52, 0.34)}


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


def tag(res, slot):
    for f in {f for v in res["verts"] for f in v.link_faces}: f.material_index = slot


def finish(obj, bm, smooth=False, bevel=0.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.faces.sort(key=lambda f: f.material_index)   # Unity numbers submeshes by first appearance: keep slot order
    bm.to_mesh(obj.data); bm.free()
    bpy.context.view_layer.objects.active = obj
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", 'BEVEL')
        mod.width = bevel; mod.segments = 2; mod.limit_method = 'ANGLE'; mod.angle_limit = math.radians(40)
    if smooth:
        for p in obj.data.polygons: p.use_smooth = True
    else:
        for p in obj.data.polygons: p.use_smooth = False


def box(bm, slot, center, size, rot=(0, 0, 0)):
    m = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1))
    tag(bmesh.ops.create_cube(bm, size=1.0, matrix=m), slot)


def beam(bm, slot, a, b, thick, depth=None):
    a, b = Vector(a), Vector(b)
    d = b - a
    q = d.to_track_quat('Y', 'Z')
    m = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((thick, d.length, depth or thick, 1))
    tag(bmesh.ops.create_cube(bm, size=1.0, matrix=m), slot)


def cyl(bm, slot, center, r, length, segs=12, r2=None, rot=(0, 0, 0)):
    m = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4()
    tag(bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r if r2 is None else r2, depth=length, matrix=m), slot)


def blob(bm, slot, center, radii, segs=10, rings=6):
    m = Matrix.Translation(center) @ Matrix.Diagonal((*radii, 1))
    tag(bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0, matrix=m), slot)


def frustum(bm, slot, z0, z1, r0, r1, segs=10):
    cyl(bm, slot, (0, 0, (z0 + z1) / 2), r0, z1 - z0, segs, r1)


def export(name):
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(filepath=os.path.join(out_dir, name), use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=True, axis_forward='-Z', axis_up='Y', object_types={'MESH'}, mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, add_leaf_bones=False)


def cloth(bm, slot, origin, width, height, wave=0.07, waves=1.6, swallow=0.28, cols=10, rows=7, phase=0.0, hang=False):
    """A flag cloth in the XZ plane hanging from x=origin (pole side) outward along +X (or down -Z if hang), with a swallow-tail cut."""
    ox, oy, oz = origin
    grid = []
    for i in range(cols + 1):
        u = i / cols
        col = []
        for j in range(rows + 1):
            v = j / rows
            # edge height shrinks toward the free end, the swallow-tail notches the middle of the free edge
            top = height * (1.0 - 0.12 * u)
            notch = swallow * u ** 3 * (1.0 - abs(v - 0.5) * 2.0) * height
            z = oz - v * top + (notch if v > 0.0 else 0.0) * 0.0
            x = ox + u * width
            y = oy + math.sin(u * math.pi * waves + phase) * wave * u + (v - 0.5) * 0.0
            if hang:
                x, z = ox + (v - 0.5) * width, oz - u * height
            col.append(bm.verts.new((x, y, z)))
        grid.append(col)
    for i in range(cols):
        for j in range(rows):
            f = bm.faces.new([grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]])
            f.material_index = slot
    # cut the swallow tail: pull the two middle vertices of the free column inward
    mid = rows // 2
    grid[cols][mid].co.x -= width * swallow
    for k in (mid - 1, mid + 1):
        if 0 < k < rows: grid[cols][k].co.x -= width * swallow * 0.45


def banner_pole(bm, slot, base, top, r=0.035):
    beam_ = Vector(top) - Vector(base)
    cyl(bm, slot, (Vector(base) + Vector(top)) / 2, r, beam_.length, 10, r * 0.8)
    blob(bm, slot, top, (r * 1.9,) * 3, 8, 5)  # finial ball


# ---------------------------------------------------------------- banner (rally flag): pole + wavy swallow-tail cloth (cloth = Banner_Team, the team colour)
reset()
obj, bm = new_object("Pole", ["wood_dark"])
banner_pole(bm, 0, (0, 0, 0.0), (0, 0, 2.5), 0.045)
cyl(bm, 0, (0, 0, 0.12), 0.2, 0.24, 10, 0.07)  # small cairn base
finish(obj, bm, smooth=True)
obj, bm = new_object("Banner_Team", ["white"])
cloth(bm, 0, (0.045, 0, 2.38), 1.05, 0.7, wave=0.09, waves=2.2)
finish(obj, bm, smooth=True)
# the cloth is one-sided: duplicate it back to back so it reads from either side
mod = obj.modifiers.new("Solid", 'SOLIDIFY'); mod.thickness = 0.015; mod.offset = 0.0
export("OV_banner.fbx")

# ---------------------------------------------------------------- palisade tile
reset()
random.seed(11)
obj, bm = new_object("Palisade", ["wood", "wood_dark"])
step = 1.0 / 3
heights = [1.55, 1.75, 1.6, 1.85, 1.7, 1.9, 1.5, 1.8, 1.65]
for ix in range(3):
    for iy in range(3):
        x, y = (ix - 1) * step + random.uniform(-0.025, 0.025), (iy - 1) * step + random.uniform(-0.025, 0.025)
        h = heights[ix * 3 + iy] + random.uniform(-0.05, 0.05)
        lean = (random.uniform(-0.03, 0.03), random.uniform(-0.03, 0.03), 0)
        cyl(bm, 0, (x, y, h / 2), 0.15, h, 12, 0.14, lean)                                 # log, slightly tapered
        cyl(bm, 0, (x, y, h + 0.1), 0.14, 0.2, 12, 0.025, lean)                            # blunted, rounded-ish tip
        cyl(bm, 1, (x, y, 0.06), 0.18, 0.12, 12, 0.16)                                     # packed earth collar
for z in (0.55, 1.2):
    for ix in range(3):
        cyl(bm, 1, ((ix - 1) * step, 0, z), 0.19, 0.06, 12, 0.19)                         # rope wraps around each log
finish(obj, bm, smooth=True)
export("OV_wall.fbx")

# ---------------------------------------------------------------- watchtower: round stone shaft, timber gallery, conical roof
reset()
random.seed(5)
obj, bm = new_object("Tower", ["stone", "stone_dark", "wood", "wood_dark", "roof"])
R0, R1 = 0.92, 0.68
frustum(bm, 0, 0.0, 3.6, R0, R1, 10)                                                      # stone shaft
for z in (0.7, 1.5, 2.3, 3.0):                                                              # darker string courses
    r = R0 + (R1 - R0) * (z / 3.6)
    cyl(bm, 1, (0, 0, z), r + 0.03, 0.09, 10)
a = -math.pi / 2                                                                            # arched door (front, -Y)
box(bm, 3, (0, -R0 + 0.02, 0.5), (0.5, 0.12, 0.85))
cyl(bm, 3, (0, -R0 + 0.02, 0.92), 0.25, 0.12, 12, rot=(math.radians(90), 0, 0))
for ang in (0.9, 2.4, 4.0, 5.5):                                                            # arrow slits
    r = R0 + (R1 - R0) * (2.0 / 3.6)
    box(bm, 3, (math.cos(ang) * r, math.sin(ang) * r, 2.0), (0.07, 0.07, 0.5), (0, 0, ang))
# timber gallery: ring deck on corbels, parapet boards between posts
cyl(bm, 2, (0, 0, 3.7), 1.0, 0.16, 12)
cyl(bm, 3, (0, 0, 3.58), 0.95, 0.08, 12, 0.8)
for k in range(8):
    ang = k * math.tau / 8
    box(bm, 3, (math.cos(ang) * 0.75, math.sin(ang) * 0.75, 3.45), (0.16, 0.32, 0.18), (0, 0, ang))   # corbels under the deck
for k in range(8):
    ang = k * math.tau / 8 + math.tau / 16
    px, py = math.cos(ang) * 0.93, math.sin(ang) * 0.93
    cyl(bm, 3, (px, py, 4.35), 0.06, 1.35, 8)                                              # roof posts
    for kk in (-1, 1):
        mid = ang + kk * math.tau / 16
        box(bm, 2, (math.cos(mid) * 0.95, math.sin(mid) * 0.95, 3.98), (0.34, 0.07, 0.42), (0, 0, mid + math.pi / 2))   # parapet boards
cyl(bm, 3, (0, 0, 5.12), 1.05, 0.1, 12)                                                    # wall plate under the roof
cyl(bm, 4, (0, 0, 5.78), 1.2, 1.2, 12, 0.04)                                               # conical roof
cyl(bm, 3, (0, 0, 6.45), 0.05, 0.4, 6)                                                     # finial spike
for sx in (-1, 1):                                                                          # ladder up the shaft
    beam(bm, 3, (sx * 0.14, -0.98, 0.2), (sx * 0.14, -0.78, 3.5), 0.05, 0.05)
for i in range(9):
    z = 0.35 + i * 0.36
    box(bm, 3, (0, -0.98 + (z - 0.2) / 3.3 * 0.2, z), (0.34, 0.05, 0.05))
finish(obj, bm, smooth=True)
obj, bm = new_object("Banner_Team", ["white"])
cloth(bm, 0, (0.93, -0.55, 5.55), 0.55, 0.4, wave=0.05, waves=1.8)
finish(obj, bm, smooth=True)
mod = obj.modifiers.new("Solid", 'SOLIDIFY'); mod.thickness = 0.012; mod.offset = 0.0
obj2, bm2 = new_object("Pole", ["wood_dark"])
banner_pole(bm2, 0, (0.93, -0.55, 4.5), (0.93, -0.55, 5.7), 0.03)
finish(obj2, bm2, smooth=True)
export("OV_tower.fbx")

# ---------------------------------------------------------------- farm (3 m x 3 m): furrowed soil, wheat tufts, rounded fence, bale, scarecrow
reset()
random.seed(7)
HALF = 1.5
obj, bm = new_object("Field", ["soil", "furrow", "wheat", "wheat_green", "wood", "wood_dark", "straw"])
box(bm, 0, (0, 0, 0.04), (3.0, 3.0, 0.08))
for ry in (-1.0, -0.5, 0.0, 0.5, 1.0):
    cyl(bm, 1, (0, ry, 0.07), 0.15, 2.5, 8, 0.11, (0, math.radians(90), 0))                 # rounded furrow ridge
    for i in range(9):
        x = -1.05 + i * 0.26 + random.uniform(-0.04, 0.04)
        slot = 2 if (i + int(ry * 2)) % 4 else 3
        for b in range(5):                                                                    # a tuft = five bent blades + an ear
            ang = b * math.tau / 5 + random.uniform(-0.3, 0.3)
            h = random.uniform(0.34, 0.52)
            lean = random.uniform(0.07, 0.16)
            base = Vector((x, ry, 0.12))
            tip = base + Vector((math.cos(ang) * lean, math.sin(ang) * lean, h))
            mid = base + Vector((math.cos(ang) * lean * 0.35, math.sin(ang) * lean * 0.35, h * 0.55))
            beam(bm, slot, base, mid, 0.035, 0.012)
            beam(bm, slot, mid, tip, 0.028, 0.01)
            blob(bm, slot, tip + Vector((0, 0, 0.02)), (0.025, 0.025, 0.06), 6, 4)         # ear
posts = [(-HALF, -HALF), (-0.5, -HALF), (0.5, -HALF), (HALF, -HALF), (HALF, -0.5), (HALF, 0.5), (HALF, HALF), (0.5, HALF), (-0.5, HALF), (-HALF, HALF), (-HALF, 0.5), (-HALF, -0.5)]
for px, py in posts:
    cyl(bm, 4, (px, py, 0.3), 0.055, 0.46, 8, 0.045)
    blob(bm, 4, (px, py, 0.55), (0.06, 0.06, 0.05), 8, 4)
def rail(a, b):
    for z in (0.22, 0.4):
        beam(bm, 5, (a[0], a[1], z), (b[0], b[1], z), 0.035, 0.035)
rail((-HALF, HALF), (HALF, HALF)); rail((-HALF, -HALF), (-HALF, HALF)); rail((HALF, -HALF), (HALF, HALF))
rail((-HALF, -HALF), (-0.5, -HALF)); rail((0.5, -HALF), (HALF, -HALF))
cyl(bm, 6, (1.05, 1.05, 0.3), 0.27, 0.56, 14, rot=(0, math.radians(90), 0))                 # hay bale
for off in (-0.16, 0.0, 0.16):
    cyl(bm, 5, (1.05 + off, 1.05, 0.3), 0.28, 0.025, 14, rot=(0, math.radians(90), 0))        # twine
for k in range(5):
    blob(bm, 6, (1.05 + random.uniform(-0.2, 0.2), 1.05 + random.uniform(-0.3, 0.3), 0.58), (0.09, 0.05, 0.03), 6, 4)   # loose straw on top
cyl(bm, 5, (-1.12, -1.12, 0.17), 0.13, 0.22, 12, 0.1)                                       # water bucket
cyl(bm, 4, (-1.12, -1.12, 0.285), 0.115, 0.025, 12)
finish(obj, bm, smooth=True)

obj, bm = new_object("Scarecrow", ["wood", "wood_dark", "straw"])
sx, sy = -0.95, 1.05
cyl(bm, 0, (sx, sy, 0.7), 0.04, 1.3, 8)                                                     # post
cyl(bm, 0, (sx, sy, 1.05), 0.03, 1.0, 8, rot=(0, math.radians(90), 0))                      # arms
blob(bm, 2, (sx, sy, 0.92), (0.15, 0.1, 0.3), 10, 6)                                        # stuffed body
blob(bm, 2, (sx, sy, 1.36), (0.13, 0.12, 0.14), 10, 6)                                      # head
cyl(bm, 1, (sx, sy, 1.47), 0.26, 0.025, 14)                                                 # hat brim
cyl(bm, 1, (sx, sy, 1.58), 0.14, 0.22, 12, 0.07)                                            # hat crown
for side in (-1, 1):
    for k in range(4):
        beam(bm, 2, (sx + side * 0.48, sy, 1.05), (sx + side * (0.56 + 0.025 * k), sy + random.uniform(-0.04, 0.04), 0.93 - 0.04 * k), 0.022, 0.018)
finish(obj, bm, smooth=True)
obj, bm = new_object("Banner_Team", ["white"])
cloth(bm, 0, (sx - 0.05, sy - 0.05, 1.02), 0.34, 0.3, wave=0.03, waves=1.5, hang=True)
finish(obj, bm, smooth=True)
mod = obj.modifiers.new("Solid", 'SOLIDIFY'); mod.thickness = 0.01; mod.offset = 0.0
export("OV_farm.fbx")
print("polish exported", out_dir)
