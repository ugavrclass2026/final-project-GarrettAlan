"""Builds the table under the city (Task 34) in headless Blender.

Run (Blender 4.2+; checked on Blender 5.3):
    blender -b --python ArtSource/Table/build_table.py
Set TABLE_PREVIEW_DIR to also render a preview PNG.

Outputs:
    Assets/FinalProject/Models/Table/Table.fbx              what Unity uses, in TABLE meters
    Assets/FinalProject/Models/Table/Textures/TableWood.png tileable wood texture, generated here
    ArtSource/Table/Table.blend                             editable source (outside Assets/ so Unity ignores it)

What it is: a plain wooden table, a top with an apron under its edges and four square legs. Its
top reaches OVERHANG (6 cm) past every edge of the city (1.25 x 0.85 m, BoardDimensions in Unity),
so it is 1.37 x 0.97 m. Tiny players see it, scaled up by S with the board (2.7 m of tabletop past
the border wall at S = 45); giants never do, because they see the real table through passthrough
(Unity's TinyModeOnly hides it in giant mode).

Modeled directly in table meters (no city-meter scaling: nothing on it is walked on). Origin = the
center of the top surface, Z up (Y up in the FBX), long side along X like the city. Unity's
BoardBuilder puts it a hair below the city's street level so the two never z-fight.
"""
import bpy, bmesh, os
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_DIR = os.path.join(REPO, "Assets", "FinalProject", "Models", "Table")
TEX_DIR = os.path.join(OUT_DIR, "Textures")
FBX_PATH = os.path.join(OUT_DIR, "Table.fbx")
BLEND_PATH = os.path.join(HERE, "Table.blend")
PREVIEW_DIR = os.environ.get("TABLE_PREVIEW_DIR")

# ------------------------------------------------------------------ dimensions (table meters)
CITY_X, CITY_Y = 1.25, 0.85     # the city model's footprint (build_city.py MAP_X / MAP_Y over S)
OVERHANG = 0.06                 # how far the top reaches past the city on every side
TOP_X = CITY_X + 2 * OVERHANG   # 1.37
TOP_Y = CITY_Y + 2 * OVERHANG   # 0.97
TOP_T = 0.03                    # top thickness
HEIGHT = 0.75                   # floor to top surface: an ordinary table
LEG_W = 0.05                    # square legs
LEG_INSET = 0.05                # leg's outer faces this far in from the top's edges
APRON_H, APRON_T = 0.08, 0.02   # the rail under the top that joins the legs
TEX_N = 1024
WOOD_TILE = 0.5                 # texture repeats every 0.5 table m (22.5 m to a tiny player)

nprng = np.random.default_rng(7)


def log(*a):
    print("[table]", *a)


# ------------------------------------------------------------------ texture
def fbm(n, beta, stretch=(1.0, 1.0)):
    """Tileable fractal noise, mean 0, std 1 (same as build_city.py)."""
    w = nprng.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None] * stretch[1]
    fx = np.fft.fftfreq(n)[None, :] * stretch[0]
    f = np.sqrt(fx ** 2 + fy ** 2)
    f[0, 0] = 1.0
    F = np.fft.fft2(w) / f ** beta
    F[0, 0] = 0
    r = np.real(np.fft.ifft2(F))
    return (r - r.mean()) / (r.std() + 1e-9)


def tex_table_wood():
    """Warm oak boards running along u (the table's long side), with grain and thin joints."""
    n = TEX_N
    grain = 0.8 * fbm(n, 1.4, stretch=(0.05, 1.0)) + 0.3 * fbm(n, 1.8)
    img = np.array((0.60, 0.42, 0.26))[None, None, :] * (1 + 0.12 * grain)[..., None]
    boards = 4                                   # boards per tile, each 12.5 cm wide on the table
    bh = n // boards
    for b in range(boards):
        img[b * bh:(b + 1) * bh] *= 1 + nprng.uniform(-0.08, 0.08)
        img[b * bh:b * bh + 2] = (0.25, 0.17, 0.10)   # joint between boards
    return np.clip(img, 0, 1)


def save_png(name, img):
    os.makedirs(TEX_DIR, exist_ok=True)
    path = os.path.join(TEX_DIR, name + ".png")
    n = img.shape[0]
    rgba = np.ones((n, n, 4), dtype=np.float32)
    rgba[..., :3] = img
    im = bpy.data.images.new(name, n, n, alpha=False)
    im.pixels.foreach_set(rgba[::-1].ravel())   # Blender images start at the bottom row
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    return im


def make_material():
    m = bpy.data.materials.new("TableWood")
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = 0.6
    tn = nt.nodes.new("ShaderNodeTexImage")
    tn.image = save_png("TableWood", tex_table_wood())
    nt.links.new(tn.outputs["Color"], bsdf.inputs["Base Color"])
    return m


# ------------------------------------------------------------------ mesh
def box_uv(p, n):
    """Box projection; on side faces the grain runs along the longer horizontal axis."""
    ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
    if az >= ax and az >= ay:
        u, v = p.x, p.y
    elif ax >= ay:
        u, v = p.y, p.z
    else:
        u, v = p.x, p.z
    return (u / WOOD_TILE, v / WOOD_TILE)


def build_table(mat):
    verts, faces, uvs = [], [], []

    def box(x0, x1, y0, y1, z0, z1, vertical_grain=False):
        quads = [
            ([(x0, y0, z0), (x0, y1, z0), (x1, y1, z0), (x1, y0, z0)], (0, 0, -1)),
            ([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], (0, 0, 1)),
            ([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], (0, -1, 0)),
            ([(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)], (0, 1, 0)),
            ([(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)], (-1, 0, 0)),
            ([(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], (1, 0, 0)),
        ]
        for pts, n in quads:
            n = Vector(n)
            base = len(verts)
            verts.extend(Vector(p) for p in pts)
            faces.append(tuple(range(base, base + 4)))
            quad_uv = [box_uv(Vector(p), n) for p in pts]
            if vertical_grain and abs(n.z) < 0.5:     # legs: grain runs down the leg
                quad_uv = [(v, u) for u, v in quad_uv]
            uvs.append(quad_uv)

    hx, hy = TOP_X / 2, TOP_Y / 2
    box(-hx, hx, -hy, hy, -TOP_T, 0.0)                                   # top
    lx, ly = hx - LEG_INSET, hy - LEG_INSET                              # legs' outer faces
    for sx in (-1, 1):
        for sy in (-1, 1):
            xa, xb = sorted((sx * lx, sx * (lx - LEG_W)))
            ya, yb = sorted((sy * ly, sy * (ly - LEG_W)))
            box(xa, xb, ya, yb, -HEIGHT, -TOP_T, vertical_grain=True)
    za, zb = -TOP_T - APRON_H, -TOP_T                                    # apron, between the legs
    ix, iy = lx - LEG_W, ly - LEG_W
    for s in (-1, 1):
        ya, yb = sorted((s * (ly - LEG_W / 2 + APRON_T / 2), s * (ly - LEG_W / 2 - APRON_T / 2)))
        box(-ix, ix, ya, yb, za, zb)                                     # long sides
        xa, xb = sorted((s * (lx - LEG_W / 2 + APRON_T / 2), s * (lx - LEG_W / 2 - APRON_T / 2)))
        box(xa, xb, -iy, iy, za, zb)                                     # short sides

    me = bpy.data.meshes.new("Table")
    me.from_pydata(verts, [], faces)
    me.materials.append(mat)
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for k, li in enumerate(poly.loop_indices):
            uvl.data[li].uv = uvs[poly.index][k]
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new("Table", me)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def render_preview(obj):
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items.keys() else 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x, scene.render.resolution_y = 1280, 800
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    cam.location = (1.6, -1.7, 0.7)
    cam.rotation_euler = (Vector((0, 0, -0.35)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    sun.data.energy = 3.0
    sun.rotation_euler = (0.7, 0.3, 0.6)
    scene.collection.objects.link(sun)
    scene.render.filepath = os.path.join(PREVIEW_DIR, "table.png")
    bpy.ops.render.render(write_still=True)
    log("preview", scene.render.filepath)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = build_table(make_material())
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    log(f"top {TOP_X:.3f} x {TOP_Y:.3f} x {TOP_T:.3f} m ({OVERHANG * 100:.0f} cm past the city), "
        f"{HEIGHT:.2f} m tall, {tris} triangles")
    os.makedirs(OUT_DIR, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH, use_selection=False, object_types={'MESH'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        bake_space_transform=False, mesh_smooth_type='FACE', use_mesh_modifiers=True,
        add_leaf_bones=False, bake_anim=False, path_mode='RELATIVE', embed_textures=False)
    log("exported", FBX_PATH)
    if PREVIEW_DIR:
        render_preview(obj)


main()
