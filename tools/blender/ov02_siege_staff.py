# OV-02: original low-poly wheeled catapult and the Numeric Adept staff (own work, no third-party asset). Run:
#   blender -b --factory-startup -P tools/blender/ov02_siege_staff.py -- <siege.fbx> <staff.fbx> <pack.fbx> <tack.fbx>
# Worker backpack (Pack): back of the wearer = Blender +Y; slots 0 leather, 1 rope (bedroll cloth), 2 dark wood, 3 iron.
# Siege: +Y is forward, Z up, metres. Separate objects so Unity can animate them: Body, Arm (origin = pivot),
# four Wheel_* (origin = hub), Panels_Team (the only team-coloured part). Material slots: 0 wood, 1 dark wood, 2 iron, 3 rope.
import bpy, bmesh, math, sys
from mathutils import Vector, Matrix, Euler

siege_out, staff_out, pack_out, tack_out = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)

COLORS = {"wood": (0.55, 0.38, 0.21), "wood_dark": (0.34, 0.22, 0.13), "iron": (0.28, 0.29, 0.32), "rope": (0.64, 0.54, 0.36),
          "leather": (0.30, 0.19, 0.11), "crystal": (0.25, 0.9, 0.95), "white": (1, 1, 1)}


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


# ---------------------------------------------------------------- catapult
PIVOT = Vector((0, 0.15, 1.25))
REST = math.radians(24)           # arm rests this far below horizontal, throwing end to the rear

# chassis, frame, torsion drum, winch
obj, bm = new_object("Body", ["wood", "wood_dark", "iron", "rope"])
for s in (-1, 1):
    box(bm, 0, (s * 0.62, 0.0, 0.62), (0.16, 3.3, 0.2))                       # side rails
    box(bm, 1, (s * 0.62, 1.78, 0.62), (0.16, 0.3, 0.14))                     # raised nose
    apex = (s * 0.7, 0.35, 1.9)                                                # A-frame legs meeting at the arm stop bar
    beam(bm, 0, (s * 0.7, -0.65, 0.72), apex, 0.13, 0.15)
    beam(bm, 0, (s * 0.7, 1.0, 0.72), apex, 0.13, 0.15)
box(bm, 0, (0, 1.6, 0.62), (1.45, 0.16, 0.16))
for y in (-1.45, -0.55, 0.45, 1.25):
    box(bm, 1, (0, y, 0.62), (1.45, 0.16, 0.16))                              # cross beams
for y in (-1.2, -0.4, 0.4, 1.2):
    box(bm, 0, (0, y, 0.72), (1.28, 0.28, 0.05))                              # deck boards
box(bm, 1, (0, 0.35, 1.9), (1.7, 0.16, 0.16))                                 # arm stop bar (the arm rests against it at the top of the throw)
cyl(bm, 3, (0, PIVOT.y, PIVOT.z), 0.23, 1.28, 'X', 10)                        # torsion rope bundle
for s in (-1, 1):
    cyl(bm, 2, (s * 0.67, PIVOT.y, PIVOT.z), 0.27, 0.07, 'X', 10)             # iron end caps
    cyl(bm, 2, (s * 0.99, -1.05, 0.45), 0.08, 0.1, 'X', 8)                    # axle ends
    cyl(bm, 2, (s * 0.99, 1.05, 0.45), 0.08, 0.1, 'X', 8)
cyl(bm, 2, (0, -1.05, 0.45), 0.055, 1.9, 'X', 6)                              # axles
cyl(bm, 2, (0, 1.05, 0.45), 0.055, 1.9, 'X', 6)
cyl(bm, 1, (0, -1.55, 1.0), 0.13, 1.2, 'X', 8)                                # winch drum
for s in (-1, 1):
    beam(bm, 2, (s * 0.62, -1.55, 1.0), (s * 0.92, -1.55, 1.38), 0.05)        # winch handles
box(bm, 2, (0, 1.92, 0.62), (0.1, 0.1, 0.34))                                 # hitch ring post
finish(obj, bm)

# throwing arm, built along -Y from the pivot, then tilted to its rest angle
obj, bm = new_object("Arm", ["wood", "wood_dark", "iron", "rope"], PIVOT)
box(bm, 0, (0, -0.8, 0), (0.17, 3.0, 0.18))                                    # main beam: short stub front, long throw end back
for y in (-0.05, -0.9, -1.75):
    box(bm, 2, (0, y, 0), (0.22, 0.09, 0.24))                                 # iron bands
box(bm, 1, (0, 0.6, 0), (0.24, 0.3, 0.26))                                    # stub block (rope hook)
bx, by = 0, -2.25                                                              # sling basket on the throwing end
box(bm, 1, (bx, by, 0.02), (0.62, 0.62, 0.07))
for s in (-1, 1):
    box(bm, 1, (s * 0.31, by, 0.14), (0.07, 0.62, 0.22))
box(bm, 1, (bx, by - 0.31, 0.14), (0.55, 0.07, 0.22))
box(bm, 3, (bx, by + 0.31, 0.1), (0.5, 0.05, 0.1))                             # leather sling strap
rot = Matrix.Rotation(REST, 4, 'X')                                            # tilt the long end down
for v in bm.verts: v.co = rot @ v.co
finish(obj, bm)

# wheels: hub at the origin, axis along X; solid rim ring + six spokes + iron hub
for name, (x, y) in {"Wheel_FL": (-0.99, 1.05), "Wheel_FR": (0.99, 1.05), "Wheel_RL": (-0.99, -1.05), "Wheel_RR": (0.99, -1.05)}.items():
    obj, bm = new_object(name, ["wood", "wood_dark", "iron", "rope"], (x, y, 0.45))
    R, segs = 0.45, 12
    for i in range(segs):
        a = i / segs * math.tau
        c = (0, math.cos(a) * (R - 0.04), math.sin(a) * (R - 0.04))
        box(bm, 1, c, (0.13, 2 * (R - 0.04) * math.sin(math.pi / segs) * 1.08, 0.09), (a + math.pi / 2, 0, 0))
    for i in range(6):
        a = i / 6 * math.tau
        beam(bm, 0, (0, 0, 0), (0, math.cos(a) * (R - 0.06), math.sin(a) * (R - 0.06)), 0.07, 0.07)
    cyl(bm, 2, (0, 0, 0), 0.11, 0.2, 'X', 8)
    finish(obj, bm)

# team-coloured side aprons (planks hung outside the rails); the only part TeamColors.Apply paints
obj, bm = new_object("Panels_Team", ["white"])
for s in (-1, 1):
    box(bm, 0, (s * 0.8, 0.1, 1.05), (0.05, 1.7, 0.5))
finish(obj, bm)

half_turn = Matrix.Rotation(math.pi, 4, 'Z')   # FBX axis conversion sends Blender +Y to Unity -Z
for o in bpy.data.objects:
    o.data.transform(half_turn); o.location = half_turn @ o.location
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=siege_out, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, axis_forward='-Z', axis_up='Y', object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False)

# ---------------------------------------------------------------- Numeric Adept staff
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
obj, bm = new_object("Staff", ["wood_dark", "leather", "iron", "crystal"])
cyl(bm, 0, (0, 0, 0.1), 0.034, 1.8, 'Z', 8)                                  # shaft, grip at the origin, axis along Z (= Unity Y)
cyl(bm, 1, (0, 0, 0), 0.043, 0.3, 'Z', 8)                                   # leather wrap
cyl(bm, 2, (0, 0, -0.82), 0.036, 0.07, 'Z', 8, 0.0)                             # ferrule point
cyl(bm, 2, (0, 0, 0.98), 0.062, 0.05, 'Z', 8)                                  # collar
for i in range(3):                                                             # claw prongs holding the crystal
    a = i / 3 * math.tau
    beam(bm, 2, (math.cos(a) * 0.05, math.sin(a) * 0.05, 1.0), (math.cos(a) * 0.085, math.sin(a) * 0.085, 1.2), 0.026)
    beam(bm, 2, (math.cos(a) * 0.085, math.sin(a) * 0.085, 1.2), (math.cos(a) * 0.04, math.sin(a) * 0.04, 1.3), 0.022)
res = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.1, matrix=Matrix.Translation((0, 0, 1.15)) @ Matrix.Diagonal((1, 1, 1.5, 1)))
for f in {f for v in res["verts"] for f in v.link_faces}: f.material_index = 3
finish(obj, bm)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=staff_out, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, axis_forward='-Z', axis_up='Y', object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False)

# ---------------------------------------------------------------- Worker backpack: rucksack, bedroll, tied tool, pot
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
obj, bm = new_object("Pack", ["leather", "rope", "wood_dark", "iron"])
box(bm, 0, (0, 0.09, 0), (0.34, 0.16, 0.40))                                   # sack
box(bm, 0, (0, 0.18, 0.1), (0.36, 0.05, 0.22))                                 # flap
box(bm, 2, (0, 0.2, 0.0), (0.05, 0.03, 0.2))                                   # wooden toggle strap
for sx in (-1, 1):
    box(bm, 0, (sx * 0.13, -0.0, 0.0), (0.05, 0.05, 0.36), (0, 0, 0))          # shoulder straps over the chest side
box(bm, 0, (0, 0.2, -0.1), (0.3, 0.07, 0.09))                                  # side pocket
cyl(bm, 1, (0, 0.1, 0.27), 0.085, 0.4, 'X', 8)                                 # bedroll on top
for sx in (-0.13, 0.13):
    cyl(bm, 0, (sx, 0.1, 0.27), 0.092, 0.035, 'X', 8)                          # bedroll ties
beam(bm, 2, (0.2, 0.2, 0.22), (0.23, 0.2, -0.3), 0.035)                        # tool handle lashed to the side
box(bm, 3, (0.235, 0.2, -0.3), (0.12, 0.04, 0.05))                             # pick head
cyl(bm, 3, (-0.12, 0.23, -0.17), 0.07, 0.09, 'Y', 8)                           # hanging cook pot
finish(obj, bm)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=pack_out, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, axis_forward='-Z', axis_up='Y', object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False)

# ---------------------------------------------------------------- Horse tack: saddle, stirrups, girth + team-coloured blanket
# Origin = top of the horse's back at the saddle; horse forward = +Y (turned to Unity +Z on export). Metres at final size.
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
obj, bm = new_object("Tack", ["leather", "iron", "wood_dark"])
box(bm, 0, (0, 0.0, 0.05), (0.30, 0.46, 0.07))                                 # seat
box(bm, 0, (0, 0.25, 0.12), (0.2, 0.06, 0.15))                                 # pommel
box(bm, 0, (0, -0.25, 0.11), (0.3, 0.07, 0.13))                                # cantle
for sx in (-1, 1):
    box(bm, 0, (sx * 0.22, 0.0, -0.02), (0.07, 0.42, 0.04), (0, -sx * 0.5, 0))     # saddle skirts
    beam(bm, 0, (sx * 0.24, 0.03, 0.0), (sx * 0.5, 0.03, -0.44), 0.03, 0.025)  # stirrup leathers
    box(bm, 1, (sx * 0.51, 0.03, -0.48), (0.11, 0.13, 0.025))                  # stirrup
    beam(bm, 0, (sx * 0.23, 0.14, -0.04), (sx * 0.46, 0.14, -0.5), 0.045, 0.02) # girth straps
    box(bm, 1, (sx * 0.43, 0.14, -0.42), (0.05, 0.05, 0.03))                    # girth buckle
box(bm, 0, (0, 0.14, -0.02), (0.18, 0.045, 0.02))
finish(obj, bm)
obj, bm = new_object("Blanket_Team", ["white"])
box(bm, 0, (0, 0.0, -0.01), (0.34, 0.82, 0.02))                                # blanket under the saddle
for sx in (-1, 1):
    box(bm, 0, (sx * 0.34, 0.0, -0.22), (0.02, 0.82, 0.46), (0, -sx * math.radians(32), 0))   # flaps hanging down the ribs
finish(obj, bm)
half_turn = Matrix.Rotation(math.pi, 4, 'Z')
for o in bpy.data.objects:
    o.data.transform(half_turn); o.location = half_turn @ o.location
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=tack_out, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, axis_forward='-Z', axis_up='Y', object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False)
