"""Builds the faceless giant mannequin (Task 21) with MPFB 2 in headless Blender.

Run (Blender 4.2+ with the MPFB extension installed):
    blender -b --python ArtSource/Mannequin/build_mannequin.py

Steps: MPFB male body -> GameEngine rig (maps to Unity Humanoid) -> bake shape keys, drop helper
geometry -> cut out the face and ears, grid-fill the holes, smooth them with a biharmonic solve and
round the face forward (egg head) -> decimate to ~12k triangles -> one gray material -> export.

Outputs:
    Assets/FinalProject/Models/Mannequin/Mannequin.fbx   (what Unity uses)
    ArtSource/Mannequin/Mannequin.blend                   (editable source)
    preview PNGs in $MANNEQUIN_PREVIEW_DIR, if set

Everything MPFB generates is CC0 (MakeHuman license), so the model is safe in this public repo.
"""
import bpy, bmesh, os, math
import numpy as np
import addon_utils
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
FBX_PATH = os.path.join(REPO, "Assets", "FinalProject", "Models", "Mannequin", "Mannequin.fbx")
BLEND_PATH = os.path.join(HERE, "Mannequin.blend")
PREVIEW_DIR = os.environ.get("MANNEQUIN_PREVIEW_DIR")

# Body shape (MPFB macro sliders, 0..1). height 0.55 on this male gives about 1.77 m.
MACROS = {"gender": 1.0, "age": 0.5, "muscle": 0.6, "weight": 0.45, "height": 0.55, "proportions": 0.75}
TARGET_TRIS = 12000     # Quest budget per giant
FACE_BULGE = 0.010      # how far the blank face is pushed forward, in meters at 1.855 m height

addon_utils.enable("bl_ext.blender_org.mpfb", default_set=True)
from bl_ext.blender_org.mpfb.services.humanservice import HumanService
from bl_ext.blender_org.mpfb.services.targetservice import TargetService
from bl_ext.blender_org.mpfb.services.exportservice import ExportService


def log(*args):
    print("[mannequin]", *args)


# ---------------------------------------------------------------- 1. body, rig, bake
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)

macro = TargetService.get_default_macro_info_dict()
macro.update(MACROS)
body = HumanService.create_human(macro_detail_dict=macro)
rig = HumanService.add_builtin_rig(body, "game_engine")

bpy.ops.object.mode_set(mode='OBJECT')
bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
bpy.context.view_layer.objects.active = body
TargetService.bake_targets(body)
ExportService.bake_modifiers_remove_helpers(body, bake_masks=True, remove_helpers=True)
me = body.data
log("baked body", len(me.vertices), "verts")

# ---------------------------------------------------------------- 2. blank face, no ears
co = np.array([v.co for v in me.vertices])
ztop = co[:, 2].max()
k = ztop / 1.855  # the offsets below were measured on a 1.855 m figure
head_cy = co[co[:, 2] > ztop - 0.26 * k][:, 1].mean()
ears_idx = body.vertex_groups["ears"].index
lips_idx = body.vertex_groups["lips"].index
head_group = body.vertex_groups["head"].index
log("height", round(float(ztop), 3))


def in_face(p):
    zc = ztop - 0.135 * k
    a, b = 0.060 * k, 0.088 * k
    return (p.x / a) ** 2 + ((p.z - zc) / b) ** 2 < 1.0


def boundary_loops(bm):
    seen = set(); loops = []
    for e in bm.edges:
        if not e.is_boundary or e in seen:
            continue
        stack = [e]; comp = []
        while stack:
            x = stack.pop()
            if x in seen:
                continue
            seen.add(x); comp.append(x)
            for v in x.verts:
                for e2 in v.link_edges:
                    if e2.is_boundary and e2 not in seen:
                        stack.append(e2)
        loops.append(comp)
    return loops


bm = bmesh.new(); bm.from_mesh(me)
deform = bm.verts.layers.deform.active
cut = set()
for v in bm.verts:
    w = v[deform]
    if w.get(ears_idx, 0.0) > 0.01 or w.get(lips_idx, 0.0) > 0.01:
        cut.add(v)
    elif in_face(v.co) and v.co.y < head_cy - 0.01 * k:
        cut.add(v)
# one more ring round the ears so the fill starts on the skull, not the ear root
cut |= {e.other_vert(v) for v in list(cut)
        if v.co.z > ztop - 0.26 * k and abs(v.co.x) > 0.055 * k for e in v.link_edges}
bmesh.ops.delete(bm, geom=list(cut), context='VERTS')

# keep the largest piece only (drops the mouth and eye interiors that were cut loose)
remaining = set(bm.verts); comps = []
while remaining:
    s = remaining.pop(); comp = {s}; stack = [s]
    while stack:
        v = stack.pop()
        for e in v.link_edges:
            o = e.other_vert(v)
            if o in remaining:
                remaining.remove(o); comp.add(o); stack.append(o)
    comps.append(comp)
comps.sort(key=len, reverse=True)
for c in comps[1:]:
    bmesh.ops.delete(bm, geom=list(c), context='VERTS')

for loop in boundary_loops(bm):  # grid fill needs an even loop
    if len(loop) % 2:
        bmesh.ops.subdivide_edges(bm, edges=[max(loop, key=lambda e: e.calc_length())], cuts=1)
n_holes = len(boundary_loops(bm))
bm.to_mesh(me); bm.free()
n_before_fill = len(me.vertices)
log("holes to fill", n_holes)

bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_mode(type='EDGE')
for _ in range(n_holes):
    bpy.ops.mesh.select_all(action='DESELECT')
    bpy.ops.mesh.select_non_manifold(extend=False, use_wire=False, use_boundary=True,
                                     use_multi_face=False, use_non_contiguous=False, use_verts=False)
    ebm = bmesh.from_edit_mesh(me)
    sel = [e for e in ebm.edges if e.select]
    if not sel:
        break
    loop = set(); stack = [sel[0]]
    while stack:
        x = stack.pop()
        if x in loop:
            continue
        loop.add(x)
        for v in x.verts:
            for e2 in v.link_edges:
                if e2.is_boundary and e2 not in loop:
                    stack.append(e2)
    for e in ebm.edges:
        e.select_set(e in loop)
    bmesh.update_edit_mesh(me)
    bpy.ops.mesh.fill_grid(span=max(1, len(loop) // 4), offset=0, use_interp_simple=False)
bpy.ops.object.mode_set(mode='OBJECT')

# Biharmonic fill: new verts plus 4 seam rings are free, the next 2 rings are held.
bm = bmesh.new(); bm.from_mesh(me)
deform = bm.verts.layers.deform.active
new = [v for v in bm.verts if v.index >= n_before_fill]
free = set(new)
for _ in range(4):
    free |= {e.other_vert(v) for v in list(free) for e in v.link_edges}
ring1 = {e.other_vert(v) for v in free for e in v.link_edges} - free
ring2 = {e.other_vert(v) for v in ring1 for e in v.link_edges} - free - ring1
ids = list(free) + list(ring1) + list(ring2)
index = {v: i for i, v in enumerate(ids)}
nf, rows = len(free), len(free) + len(ring1)
L = np.zeros((rows, len(ids)))
for v in ids[:rows]:
    i = index[v]
    nb = [e.other_vert(v) for e in v.link_edges]
    for o in nb:
        L[i, index[o]] += 1.0 / len(nb)
    L[i, i] -= 1.0
L2 = L[:nf, :rows] @ L
X = np.array([v.co for v in ids])
sol = np.linalg.solve(L2[:, :nf], -L2[:, nf:] @ X[nf:])
# round the face out: a dome (zero on the patch edge) pushed forward
dome = np.linalg.solve(L[:nf, :nf], -np.ones(nf))
s = np.clip(dome / max(dome.max(), 1e-9), 0.0, 1.0)
sol[:, 1] -= FACE_BULGE * k * s * s * (3.0 - 2.0 * s)
for v, p in zip(ids[:nf], sol):
    v.co = Vector(p)
for v in new:  # new verts follow the head bone only
    v[deform].clear()
    v[deform][head_group] = 1.0
bm.normal_update()
bm.to_mesh(me); bm.free()
log("blanked face, mesh now", len(me.vertices), "verts")

# ---------------------------------------------------------------- 3. decimate, material, names
tris = sum(len(p.vertices) - 2 for p in me.polygons)
dec = body.modifiers.new("Decimate", 'DECIMATE')
dec.decimate_type = 'COLLAPSE'
dec.ratio = min(1.0, TARGET_TRIS / tris)
dec.use_symmetry = True
dec.symmetry_axis = 'X'
bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.modifier_move_to_index(modifier="Decimate", index=0)
bpy.ops.object.modifier_apply(modifier="Decimate")
for p in me.polygons:
    p.use_smooth = True
tris = sum(len(p.vertices) - 2 for p in me.polygons)
log("decimated to", tris, "triangles")

me.materials.clear()
mat = bpy.data.materials.get("Mannequin") or bpy.data.materials.new("Mannequin")
mat.diffuse_color = (0.55, 0.55, 0.57, 1.0)
mat.use_nodes = True
bsdf = mat.node_tree.nodes.get("Principled BSDF")
if bsdf:
    bsdf.inputs["Base Color"].default_value = (0.55, 0.55, 0.57, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.6
me.materials.append(mat)

# drop vertex groups that no bone uses (MPFB helper/joint groups)
bone_names = {b.name for b in rig.data.bones}
for g in list(body.vertex_groups):
    if g.name not in bone_names:
        body.vertex_groups.remove(g)

rig.name = rig.data.name = "Mannequin"
body.name = me.name = "MannequinBody"

# ---------------------------------------------------------------- 4. previews, save, export
if PREVIEW_DIR:
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.render.resolution_x, scene.render.resolution_y = 700, 900
    cam = bpy.data.objects.new("PreviewCam", bpy.data.cameras.new("PreviewCam"))
    scene.collection.objects.link(cam)
    cam.data.type = 'ORTHO'
    scene.camera = cam
    zc = ztop - 0.12 * k
    views = [("front", (0, -6, ztop / 2), (0, 0, ztop / 2), ztop * 1.1),
             ("threequarter", (4.2, -4.2, ztop / 2), (0, 0, ztop / 2), ztop * 1.1),
             ("back", (0, 6, ztop / 2), (0, 0, ztop / 2), ztop * 1.1),
             ("head", (2.1, -2.1, zc), (0, head_cy, zc), 0.32),
             ("head_side", (3, head_cy, zc), (0, head_cy, zc), 0.32)]
    for name, loc, target, scale in views:
        cam.location = Vector(loc)
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        cam.data.ortho_scale = scale
        scene.render.filepath = os.path.join(PREVIEW_DIR, f"mannequin_{name}.png")
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)

bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)

os.makedirs(os.path.dirname(FBX_PATH), exist_ok=True)
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True)
body.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(
    filepath=FBX_PATH,
    use_selection=True,
    object_types={'ARMATURE', 'MESH'},
    apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z',
    axis_up='Y',
    bake_space_transform=True,
    mesh_smooth_type='FACE',
    use_armature_deform_only=True,
    add_leaf_bones=False,
    bake_anim=False,
    path_mode='AUTO',
)
log("exported", FBX_PATH)
log("DONE")
