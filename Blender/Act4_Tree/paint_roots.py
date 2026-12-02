# Act 4: applies a painted top view to the root particles (RootCloud.glb, what Orb Roots emits from).
#   paint_roots.bat (double click), or: blender -b --factory-startup --python paint_roots.py [-- --out other.glb]
# RootMap_Paint.png (here, created on the first run as a copy of RootMap.png) is compared with RootMap.png:
#   white painted black  -> those roots are removed (grey = thinned out)
#   black painted white  -> new roots (grey = fewer particles), at the depth of the nearest generated roots
#   unchanged            -> the generated roots, untouched
# Always starts from RootCloud_Base.glb (the generated roots), so painting can be redone or undone at any time.
import bpy, json, math, os, shutil, struct, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
MAP = os.path.join(ROOT, "Assets", "Acts", "Act4_SeeThrough", "Roots", "RootMap.png")
CLOUD = os.path.join(ROOT, "Assets", "StreamingAssets", "emitters", "RootCloud.glb")
BASE = os.path.join(HERE, "RootCloud_Base.glb")
MAP_SIZE = 24.0            # metres covered by the map (make_root_map.py)
TOLERANCE = 0.15           # smaller brightness changes are ignored
QUAD_AREA = 3.59e-4        # surface per quad of the generated roots (m2): new roots get the same particle density
PATCH = 0.01               # size of a new root's quads (m)
MAX_RADIUS = 0.06          # thickest new root (half, m); wider areas become a slab of that thickness
HILL_R, TREE_LIFT = 50.0, 1.63
SEED = 11

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def option(name, default):
    return args[args.index(name) + 1] if name in args else default
OUT = option("--out", CLOUD)
PAINT = option("--paint", os.path.join(HERE, "RootMap_Paint.png"))

if not os.path.exists(BASE):
    shutil.copyfile(CLOUD, BASE)
    print("Saved the generated roots as", BASE)
if not os.path.exists(PAINT):
    shutil.copyfile(MAP, PAINT)
    print("RESULT created %s: paint on it, then run this again." % PAINT)
    sys.exit(0)

def load(path, size=None):
    im = bpy.data.images.load(path)
    if size and tuple(im.size) != size:
        print("NOTE: %s is %d x %d, resized to %d x %d" % (os.path.basename(path), im.size[0], im.size[1], size[0], size[1]))
        if im.size[0] != im.size[1]:
            sys.exit("RESULT stopped: the painted map must stay square")
        im.scale(*size)
    w, h = im.size
    px = np.empty(w * h * im.channels, np.float32); im.pixels.foreach_get(px)
    px = px.reshape(h, w, im.channels)
    a = px[:, :, :3].max(-1) if im.channels >= 3 else px[:, :, 0]
    if im.channels == 4: a = a * px[:, :, 3]           # transparent = black
    return a                                           # row 0 = bottom of the image = scan -Y

old = load(MAP)
S = old.shape[0]
new = load(PAINT, (S, S))
px_m = MAP_SIZE / S
erased = (old > TOLERANCE) & (old - new > TOLERANCE)
added = (old <= TOLERANCE) & (new - old > TOLERANCE)
roots_px = (old > TOLERANCE).sum()
print("map: erased %.1f %% of the roots, added %.1f %%" % (100.0 * erased.sum() / roots_px, 100.0 * added.sum() / roots_px))

# ---- the generated roots (glTF axes: scan x, scan z, -scan y)
raw = open(BASE, "rb").read()
jl = struct.unpack("<I", raw[12:16])[0]
gltf = json.loads(raw[20:20 + jl]); blob = raw[20 + jl + 8:]
def accessor(k, dtype, comps):
    ac = gltf["accessors"][k]; bv = gltf["bufferViews"][ac["bufferView"]]
    return np.frombuffer(blob, dtype, ac["count"] * comps, bv.get("byteOffset", 0) + ac.get("byteOffset", 0)).reshape(-1, comps)
prim = gltf["meshes"][0]["primitives"][0]
P = accessor(prim["attributes"]["POSITION"], np.float32, 3)
N = accessor(prim["attributes"]["NORMAL"], np.float32, 3)
index_type = {5125: np.uint32, 5123: np.uint16}[gltf["accessors"][prim["indices"]]["componentType"]]
I = accessor(prim["indices"], index_type, 1).reshape(-1, 3).astype(np.uint32)

if not erased.any() and not added.any():
    with open(OUT, "wb") as f: f.write(raw)
    print("RESULT nothing painted: %s is the generated roots (%d triangles)" % (OUT, len(I)))
    sys.exit(0)

rng = np.random.default_rng(SEED)
def box(a, k):
    c = np.cumsum(np.cumsum(np.pad(a.astype(np.float64), ((k + 1, k), (k + 1, k))), 0), 1)
    return c[2 * k + 1:, 2 * k + 1:] - c[:-2 * k - 1, 2 * k + 1:] - c[2 * k + 1:, :-2 * k - 1] + c[:-2 * k - 1, :-2 * k - 1]
def pixel(xs, ys):
    return np.clip(((ys + MAP_SIZE / 2) / px_m).astype(int), 0, S - 1), np.clip(((xs + MAP_SIZE / 2) / px_m).astype(int), 0, S - 1)

# ---- 1. erase: each triangle is kept with a chance equal to the share of white left under it (the mesh reaches a
# little past the map's white, so a triangle over black looks at the white around it)
C = P[I].mean(1)
v, u = pixel(C[:, 0], -C[:, 2])
white = old > TOLERANCE
left = np.where(erased, new / np.maximum(old, 1e-3), 1.0) * white
keep = np.where(white[v, u], left[v, u], -1.0)
for k in (4, 16):
    todo = keep < 0
    if not todo.any(): break
    cnt, tot = box(white, k)[v, u], box(left, k)[v, u]
    share = np.where(cnt > 0.5, tot / np.maximum(cnt, 1), -1.0)
    keep = np.where(todo, share, keep)
keep[keep < 0] = 1.0
I_kept = I[rng.random(len(I)) < keep + 1e-6 * (keep > 1e-3)]

# ---- 2. add: small quads scattered on round roots as wide as the strokes
def grid_depth(n):                                     # mean height of the generated roots, holes filled from coarser grids
    cell = MAP_SIZE / n
    gi = np.clip(((P[:, 0] + MAP_SIZE / 2) / cell).astype(int), 0, n - 1)
    gj = np.clip(((-P[:, 2] + MAP_SIZE / 2) / cell).astype(int), 0, n - 1)
    w = np.zeros((n, n)); s = np.zeros((n, n))
    np.add.at(w, (gj, gi), 1.0); np.add.at(s, (gj, gi), P[:, 1])
    if n <= 4:
        return np.where(w > 0, s / np.maximum(w, 1), s.sum() / w.sum())
    f = np.pad(grid_depth(n // 2), 1, mode="edge")     # bilinear upsample
    ii = (np.arange(n) + 0.5) / 2 - 0.5 + 1
    i0 = np.floor(ii).astype(int); t = ii - i0
    f = f[i0] * (1 - t)[:, None] + f[i0 + 1] * t[:, None]
    f = f[:, i0] * (1 - t)[None] + f[:, i0 + 1] * t[None]
    return np.where(w > 0, s / np.maximum(w, 1), f)

verts = np.zeros((0, 3), np.float32); norms = verts; tris = np.zeros((0, 3), np.uint32)
if added.any():
    def neighbours(a):
        p = np.pad(a, 1)
        return p[:-2, 1:-1], p[2:, 1:-1], p[1:-1, :-2], p[1:-1, 2:]
    def erode(a):
        n1, n2, n3, n4 = neighbours(a); return a & n1 & n2 & n3 & n4
    def dilate(a):
        n1, n2, n3, n4 = neighbours(a); return a | n1 | n2 | n3 | n4
    levels = max(2, int(MAX_RADIUS / px_m))
    dist = np.zeros((S, S), np.float32); rad = np.zeros((S, S), np.float32)
    a = added
    for k in range(1, levels + 1):                     # dist: pixels to the stroke's edge; rad: half width of the stroke there
        if not a.any(): break
        dist[a] = k
        o = a
        for _ in range(k - 1): o = dilate(o)
        rad[o & added] = k
        a = erode(a)
    d = np.maximum(dist - 0.5, 0); r = np.maximum(rad, 1)
    bulge = np.sqrt(np.maximum(2 * r * d - d * d, 0)) * px_m
    # quads per pixel: the round root's surface (pi times its width), fewer where the paint is grey
    e = np.where(added, np.clip(new, 0, 1), 0).ravel() * (math.pi * px_m * px_m / QUAD_AREA)
    cum = np.cumsum(e, dtype=np.float64) + rng.random()
    count = np.diff(np.floor(np.concatenate([[0.0], cum]))).astype(int)
    at = np.repeat(np.arange(len(count)), count)
    quads = len(at)
    row, col = np.divmod(at, S)
    x = (col + rng.random(quads)) * px_m - MAP_SIZE / 2
    y = (row + rng.random(quads)) * px_m - MAP_SIZE / 2
    G = 256
    D = grid_depth(G)
    for _ in range(2): D = box(np.pad(D, 1, mode="edge"), 1)[1:-1, 1:-1] / 9.0
    fx = np.clip((x + MAP_SIZE / 2) / MAP_SIZE * G - 0.5, 0, G - 1.001)
    fy = np.clip((y + MAP_SIZE / 2) / MAP_SIZE * G - 0.5, 0, G - 1.001)
    x0, y0 = fx.astype(int), fy.astype(int); tx, ty = fx - x0, fy - y0
    z = (D[y0, x0] * (1 - tx) + D[y0, x0 + 1] * tx) * (1 - ty) + (D[y0 + 1, x0] * (1 - tx) + D[y0 + 1, x0 + 1] * tx) * ty
    far = np.hypot(x, y)
    hill = np.sqrt(np.maximum(HILL_R ** 2 - far ** 2, 0)) - HILL_R - TREE_LIFT
    h_ = bulge[row, col]
    z = np.where(far > 2.0, np.minimum(z, hill - 0.05 - h_), z)      # stays under the grass
    side = np.where(rng.random(quads) < 0.5, -1.0, 1.0)              # top or underside of the root
    z = z + side * h_
    s = PATCH / 2
    corner = np.array([(-s, -s), (s, -s), (s, s), (-s, s)])
    vx = x[:, None] + corner[:, 0]; vy = y[:, None] + corner[:, 1]
    verts = np.stack([vx, np.repeat(z[:, None], 4, 1), -vy], -1).reshape(-1, 3).astype(np.float32)
    norms = np.zeros_like(verts); norms[:, 1] = np.repeat(side, 4)
    b = np.arange(quads)[:, None] * 4
    up = np.concatenate([b + [0, 1, 2], b + [0, 2, 3]], 1)
    down = np.concatenate([b + [0, 2, 1], b + [0, 3, 2]], 1)
    tris = np.where(side[:, None] > 0, up, down).reshape(-1, 3).astype(np.uint32)

if len(I_kept) + len(tris) == 0:
    sys.exit("RESULT stopped: the painted map is all black, nothing written")

# ---- 3. write (only the vertices in use)
V = np.concatenate([P, verts]); NN = np.concatenate([N, norms])
T = np.concatenate([I_kept, tris + np.uint32(len(P))])
used, inv = np.unique(T.ravel(), return_inverse=True)
V = V[used].astype("<f4"); NN = NN[used].astype("<f4"); T = inv.reshape(-1).astype("<u4")
parts = [V.tobytes(), NN.tobytes(), T.tobytes()]
off = [0, len(parts[0]), len(parts[0]) + len(parts[1])]
g = {"asset": {"generator": "Soledad paint_roots.py", "version": "2.0"}, "scene": 0, "scenes": [{"name": "Scene", "nodes": [0]}],
     "nodes": [{"mesh": 0, "name": "RootCloud"}],
     "meshes": [{"name": "RootCloud", "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1}, "indices": 2}]}],
     "accessors": [
         {"bufferView": 0, "componentType": 5126, "count": len(V), "type": "VEC3", "max": V.max(0).tolist(), "min": V.min(0).tolist()},
         {"bufferView": 1, "componentType": 5126, "count": len(V), "type": "VEC3"},
         {"bufferView": 2, "componentType": 5125, "count": len(T), "type": "SCALAR"}],
     "bufferViews": [{"buffer": 0, "byteOffset": off[k], "byteLength": len(parts[k]), "target": 34962 if k < 2 else 34963} for k in range(3)],
     "buffers": [{"byteLength": sum(map(len, parts))}]}
js = json.dumps(g).encode(); js += b" " * (-len(js) % 4)
body = b"".join(parts)
tmp = OUT + ".tmp"
with open(tmp, "wb") as f:
    f.write(struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(js) + 8 + len(body)))
    f.write(struct.pack("<I4s", len(js), b"JSON") + js + struct.pack("<I4s", len(body), b"BIN\0") + body)
os.replace(tmp, OUT)
print("RESULT %s: kept %d of %d triangles, added %d, %.1f MB" % (OUT, len(I_kept), len(I), len(tris), os.path.getsize(OUT) / 1e6))
