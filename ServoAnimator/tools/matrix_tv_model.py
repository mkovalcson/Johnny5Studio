"""Late-1950s console television (AWA "Deep Image" Radiola style) for the Matrix Construct backdrop.

Built from a photo of the real set, with square 90-degree cabinet corners (the photo shows
parallax, not a tapered cabinet): a mahogany cabinet with a tan laminate front, edged in brass, a deep lavender-silver
mask tapering back to a rounded CRT face, a mahogany control panel with two large dials and a
chrome escutcheon holding three small knobs, gold "Deep Image" and "Radiola" lettering, and four
tapered mahogany legs with brass feet. Rabbit-ear antenna on top: a dark domed base, a round loop
antenna, and two telescoping chrome rods. The whole set is scaled 20% (SCALE) after it is built.

Units are metres in the set's own frame: +X is the front (the screen faces +X), +Y the set's
left (the viewer's right), +Z up, origin on the floor under the middle of the cabinet.

build() returns {material: (vertices (N,3), triangles (M,3))}. Lettering uses VTK's vector font,
so run it with the CAD environment (ServoAnimator/tools/cad-bolts-env).
"""
import numpy as np

from matrix_chair_model import Mesh, add_lathe, add_superellipsoid, axis_to, grid_faces, rot_x, rot_y, rot_z, write_stl

MATERIALS = {
    # name: (rgb, specular, specular power)
    'tv_laminate': ((0.66, 0.52, 0.31), 0.25, 18),
    'tv_cabinet_wood': ((0.50, 0.16, 0.09), 0.40, 24),     # the same mahogany as the control panel
    'tv_brass': ((0.80, 0.64, 0.32), 0.80, 40),
    'tv_mask': ((0.71, 0.67, 0.75), 0.55, 30),
    'tv_crt': ((0.07, 0.08, 0.08), 0.90, 60),
    'tv_mahogany': ((0.50, 0.16, 0.09), 0.40, 24),
    'tv_cream': ((0.87, 0.80, 0.62), 0.45, 24),
    'tv_dial_black': ((0.06, 0.06, 0.06), 0.40, 24),
    'tv_chrome': ((0.82, 0.82, 0.85), 0.90, 60),
    'tv_leg': ((0.40, 0.16, 0.10), 0.40, 24),
}

WIDTH, HEIGHT, DEPTH = 0.66, 0.64, 0.50      # cabinet
LEG_HEIGHT = 0.24
BOTTOM = LEG_HEIGHT
TOP = BOTTOM + HEIGHT
FRONT = DEPTH / 2
FRAME = 0.045                                 # tan frame round the mask
MASK_BOTTOM = BOTTOM + 0.145                  # top of the rail above the controls
MASK_DEPTH = 0.15


def add_box(mesh, centre, size, rotation=None):
    """A sharp-edged box (each face has its own vertices so it shades flat)."""
    c = np.asarray(centre, float); h = np.asarray(size, float) / 2
    R = np.eye(3) if rotation is None else np.asarray(rotation)
    corners = np.array([[sx, sy, sz] for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]) * h
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    for quad in faces:
        v = corners[list(quad)] @ R.T + c
        mesh.add(v, [[0, 1, 2], [0, 2, 3]])


def superellipse(a, b, n, count, cy=0.0, cz=0.0):
    """Closed (y, z) outline; n large is nearly a rectangle, n = 4 a CRT-style rounded rectangle."""
    t = np.linspace(0, 2 * np.pi, count, endpoint=False)
    c, s = np.cos(t), np.sin(t)
    return np.stack([cy + a * np.sign(c) * np.abs(c) ** (2 / n), cz + b * np.sign(s) * np.abs(s) ** (2 / n)], 1)


def text_mesh(text, height, depth):
    """Extruded lettering in the XY plane (baseline at y = 0, starting at x = 0), height metres tall."""
    import vtk
    from vtk.util.numpy_support import vtk_to_numpy
    src = vtk.vtkVectorText(); src.SetText(text)
    ext = vtk.vtkLinearExtrusionFilter(); ext.SetInputConnection(src.GetOutputPort())
    ext.SetExtrusionTypeToVectorExtrusion(); ext.SetVector(0, 0, 1); ext.SetScaleFactor(1); ext.CappingOn()
    tri = vtk.vtkTriangleFilter(); tri.SetInputConnection(ext.GetOutputPort()); tri.Update()
    out = tri.GetOutput()
    v = vtk_to_numpy(out.GetPoints().GetData()).astype(float)
    f = vtk_to_numpy(out.GetPolys().GetConnectivityArray()).reshape(-1, 3)
    v[:, :2] -= v[:, :2].min(axis=0)
    scale = height / max(v[:, 1].max(), 1e-9)
    v[:, :2] *= scale; v[:, 2] *= depth
    return v, f


def add_text(mesh, text, height, origin, right, up, depth=0.0012, italic=0.25):
    v, f = text_mesh(text, height, depth)
    v[:, 0] += italic * v[:, 1]                       # slant, closer to the script badges
    right = np.asarray(right, float); up = np.asarray(up, float); out = np.cross(right, up)
    width = v[:, 0].max()
    p = np.asarray(origin, float) + np.outer(v[:, 0] - width / 2, right) + np.outer(v[:, 1], up) + np.outer(v[:, 2], out)
    mesh.add(p, f)
    return width


def cabinet(meshes):
    lam, wood, brass = meshes['tv_laminate'], meshes['tv_cabinet_wood'], meshes['tv_brass']
    w, d = WIDTH / 2, DEPTH / 2
    zc = (BOTTOM + TOP) / 2
    # Brown wood shell: top, bottom, sides and back. It stops just behind the tan front frame,
    # so the two never share a face.
    t, f = 0.018, 0.03
    shell_depth, shell_x = DEPTH - f, -f / 2
    add_box(wood, (shell_x, 0, TOP - t / 2), (shell_depth, WIDTH, t))
    add_box(wood, (shell_x, 0, BOTTOM + t / 2), (shell_depth, WIDTH, t))
    for s in (1, -1):
        add_box(wood, (shell_x, s * (w - t / 2), zc), (shell_depth, t, HEIGHT))
    add_box(wood, (-d + 0.01, 0, zc), (0.02, WIDTH - 0.002, HEIGHT - 0.002))
    # Front frame round the mask, the rail above the controls, and the bottom rail.
    f = 0.03
    add_box(lam, (FRONT - f / 2, 0, TOP - FRAME / 2), (f, WIDTH, FRAME))
    for s in (1, -1):
        add_box(lam, (FRONT - f / 2, s * (w - FRAME / 2), (MASK_BOTTOM + TOP) / 2), (f, FRAME, TOP - MASK_BOTTOM))
    add_box(lam, (FRONT - f / 2, 0, MASK_BOTTOM - 0.01), (f, WIDTH, 0.02))
    add_box(lam, (FRONT - f / 2, 0, BOTTOM + 0.015), (f, WIDTH, 0.03))
    # Control-panel surround (tan), a little proud of the mahogany panel.
    surround = 0.057
    for s in (1, -1):
        add_box(lam, (FRONT - f / 2, s * (w - surround / 2), (BOTTOM + MASK_BOTTOM) / 2), (f, surround, MASK_BOTTOM - BOTTOM))

    # Brass edging: the front edges of the cabinet, a line under the mask and along the bottom rail.
    b = 0.004
    for s in (1, -1):
        add_box(brass, (FRONT + b / 2, s * (w - b / 2), zc), (b, b, HEIGHT))
    add_box(brass, (FRONT + b / 2, 0, TOP - b / 2), (b, WIDTH, b))
    add_box(brass, (FRONT + b / 2, 0, BOTTOM + b / 2), (b, WIDTH, b))
    add_box(brass, (FRONT + b / 2, 0, MASK_BOTTOM - 0.002), (b, WIDTH - 2 * FRAME + 0.01, 0.003))
    add_box(brass, (FRONT + b / 2, 0, BOTTOM + 0.03), (b, WIDTH - 2 * surround + 0.01, 0.003))
    # Brass top edge along the sides, as on the photo.
    for s in (1, -1):
        add_box(brass, (0, s * (w + b / 2 - 0.001), TOP - b / 2 + 0.0015), (DEPTH, b, b))


def mask_and_screen(meshes):
    mask, crt, brass = meshes['tv_mask'], meshes['tv_crt'], meshes['tv_brass']
    count = 160
    outer_a, outer_b = WIDTH / 2 - FRAME, (TOP - FRAME - MASK_BOTTOM) / 2
    centre_z = MASK_BOTTOM + outer_b
    inner_a, inner_b = 0.268, 0.208          # opening reaches close to the mask's outer edge
    inner_z = centre_z + 0.006
    outer = superellipse(outer_a, outer_b, 14, count, 0, centre_z)
    inner = superellipse(inner_a, inner_b, 5.0, count, 0, inner_z)
    # Trumpet-shaped tunnel: shallow near the front, curving into the screen opening.
    rings = []
    for k, f in enumerate(np.linspace(0, 1, 26)):
        ease = 1 - (1 - f) ** 2.2
        yz = outer * (1 - ease) + inner * ease
        x = FRONT - 0.03 - MASK_DEPTH * f
        rings.append(np.column_stack([np.full(count, x), yz]))
    rings = np.asarray(rings)
    mask.add_grid(rings, wrap_v=True)
    # Lip where the mask meets the frame.
    lip = np.stack([rings[0] + [0.004, 0, 0], rings[0]], 0)
    lip[0, :, 1:] = outer * 1.012          # inside the tan frame, not along its inner faces (they would flicker)
    mask.add_grid(lip, wrap_v=True)

    # CRT face: a gently domed rounded rectangle just behind the opening.
    n_r = 24
    face = []
    # Recessed 12 mm behind the mask's back edge and 4% larger than the opening: the mask covers the rim
    # with a clear gap. Meeting it a few millimetres away on the same outline flickered at a distance.
    x_back = FRONT - 0.03 - MASK_DEPTH - 0.012
    crt_outline = superellipse(inner_a * 1.04, inner_b * 1.04, 5.0, count, 0, inner_z)
    for r in np.linspace(1, 0.03, n_r):
        ring = crt_outline
        yz = np.column_stack([ring[:, 0] * r, inner_z + (ring[:, 1] - inner_z) * r])
        dome = 0.024 * (1 - r ** 2)
        face.append(np.column_stack([np.full(count, x_back + dome), yz]))
    face = np.asarray(face)
    crt.add_grid(face, wrap_v=True)
    tip = np.array([x_back + 0.024, 0.0, inner_z])          # close the dome with a fan, no pinched pole
    crt.add(np.vstack([face[-1], tip]), [[k, (k + 1) % count, count] for k in range(count)])

    # "Deep Image" badge on the lower left of the mask, lying on the mask's sloping lower face.
    ring_k = 9
    y0 = -0.13
    idx = np.argmin(np.where(rings[ring_k][:, 2] < centre_z, np.abs(rings[ring_k][:, 1] - y0), 9))
    p = rings[ring_k][idx]
    q = rings[ring_k + 4][idx]
    up = (q - p) / np.linalg.norm(q - p)
    right = np.array([0, 1.0, 0])
    normal = np.cross(right, up)
    base = p + normal * 0.0025 - up * 0.004
    width = add_text(brass, 'Deep Image', 0.016, base + right * 0.05, right, up)
    add_superellipsoid(brass, base + right * (0.05 - width / 2 - 0.016) + up * 0.008, (0.011, 0.0075, 0.0015),
                       0.6, 1.0, rotation=np.column_stack([right, up, normal]), n_lat=12, n_lon=24)


def controls(meshes):
    mahog, cream, black, chrome, brass = (meshes[k] for k in ('tv_mahogany', 'tv_cream', 'tv_dial_black', 'tv_chrome', 'tv_brass'))
    surround = 0.057
    panel_bottom, panel_top = BOTTOM + 0.03, MASK_BOTTOM - 0.02
    zc = (panel_bottom + panel_top) / 2
    x_face = FRONT - 0.012
    add_box(mahog, (x_face - 0.01, 0, zc), (0.02, WIDTH - 2 * surround, panel_top - panel_bottom))

    # Two large dials: fluted cream ring, black numbered face, chrome centre cap.
    for y in (-0.19, 0.19):
        centre = np.array([x_face, y, zc])
        fluted = []
        for a in np.linspace(0, 2 * np.pi, 96, endpoint=False):
            fluted.append(0.037 + 0.0015 * np.cos(28 * a))
        prof = [(0.0, 0.0), (0.039, 0.0), (0.039, 0.004), (0.036, 0.016), (0.031, 0.02), (0.027, 0.02)]
        add_lathe(cream, prof, centre, axis=(1, 0, 0), segments=96, cap=False)
        add_lathe(black, [(0.027, 0.019), (0.027, 0.021), (0.0, 0.021)], centre, axis=(1, 0, 0), segments=48, cap=False)
        for k in range(10):
            a = np.radians(-150 + k * 30)
            tick = centre + np.array([0.0215, 0.019 * np.cos(a), 0.019 * np.sin(a)])
            add_box(cream, tick, (0.002, 0.003, 0.0015), rotation=rot_x(a))
        add_lathe(chrome, [(0.011, 0.018), (0.011, 0.03), (0.009, 0.034), (0.004, 0.0352), (0.001, 0.0354)],
                  centre, axis=(1, 0, 0), segments=32, cap=True)
        add_lathe(brass, [(0.0405, 0.0), (0.0405, 0.002), (0.039, 0.003)], centre, axis=(1, 0, 0), segments=96, cap=False)

    # Chrome escutcheon with a black plate, a chrome bar and three small cream knobs.
    esc_w, esc_h = 0.223, 0.04
    add_superellipsoid(chrome, (x_face + 0.003, 0, zc + 0.006), (0.004, esc_w / 2, esc_h / 2), 0.2, 0.15, n_lat=16, n_lon=64)
    add_superellipsoid(black, (x_face + 0.008, 0, zc + 0.006), (0.002, esc_w / 2 - 0.006, esc_h / 2 - 0.005), 0.2, 0.15, n_lat=12, n_lon=48)
    add_box(chrome, (x_face + 0.0115, 0, zc + 0.006), (0.002, esc_w - 0.03, 0.003))
    add_superellipsoid(chrome, (x_face + 0.004, 0, zc - 0.021), (0.005, 0.1, 0.004), 0.3, 0.2, n_lat=12, n_lon=48)
    for y in (-0.065, 0.0, 0.065):
        c = np.array([x_face + 0.0115, y, zc + 0.006])
        add_lathe(brass, [(0.0, 0.0), (0.0135, 0.0), (0.0135, 0.002), (0.0125, 0.003)], c, axis=(1, 0, 0), segments=32, cap=False)
        add_lathe(cream, [(0.012, 0.002), (0.012, 0.012), (0.0105, 0.015), (0.006, 0.0158), (0.0015, 0.016)], c, axis=(1, 0, 0), segments=32, cap=True)
        add_lathe(chrome, [(0.0045, 0.013), (0.0045, 0.0175), (0.001, 0.0178)], c, axis=(1, 0, 0), segments=16, cap=True)

    # "Radiola" on the bottom rail.
    add_text(meshes['tv_brass'], 'Radiola', 0.012, (FRONT + 0.0015, -0.02, BOTTOM + 0.007), (0, 1, 0), (0, 0, 1), depth=0.001)


def legs(meshes):
    wood, brass = meshes['tv_leg'], meshes['tv_brass']
    inset_y, inset_x = 0.095, 0.07
    for sx in (1, -1):
        for sy in (1, -1):
            top = np.array([sx * (DEPTH / 2 - inset_x), sy * (WIDTH / 2 - inset_y), BOTTOM])
            splay = np.array([sx * 0.06, sy * 0.10, -1.0]); splay /= np.linalg.norm(splay)
            # Lift the tilted foot so the low edge of its brass cap, not its centre, touches the floor.
            lift = 0.0125 * np.sqrt(1 - splay[2] ** 2)
            length = (LEG_HEIGHT - lift) / -splay[2]
            foot = top + splay * length
            add_lathe(wood, [(0.0, 0.0), (0.012, 0.0), (0.019, length * 0.55), (0.021, length - 0.01), (0.024, length), (0.0, length)],
                      foot, axis=-splay, segments=28, cap=False)
            add_lathe(brass, [(0.0, 0.0), (0.0125, 0.0), (0.0125, 0.03), (0.0115, 0.032), (0.0, 0.032)],
                      foot, axis=-splay, segments=28, cap=False)
            add_box(wood, top + np.array([0, 0, -0.004]), (0.05, 0.05, 0.012))


def add_torus(mesh, centre, ring_radius, tube_radius, normal, segments=72, sides=12):
    """A ring whose axis is normal (the ring itself lies across it)."""
    R = axis_to(normal)
    u = np.linspace(0, 2 * np.pi, segments, endpoint=False)
    v = np.linspace(0, 2 * np.pi, sides, endpoint=False)
    U, V = np.meshgrid(u, v, indexing='ij')
    p = np.stack([(ring_radius + tube_radius * np.cos(V)) * np.cos(U),
                  (ring_radius + tube_radius * np.cos(V)) * np.sin(U),
                  tube_radius * np.sin(V)], -1)
    mesh.add_grid(p @ R.T + np.asarray(centre), wrap_u=True, wrap_v=True)


def antenna(meshes):
    """Rabbit ears on top of the cabinet: a dark domed base, a round loop antenna standing in the
    middle, and two telescoping chrome rods spread in a V."""
    dark, chrome = meshes['tv_dial_black'], meshes['tv_chrome']
    x0 = -0.03                                     # a little behind the middle of the top
    add_superellipsoid(dark, (x0, 0, TOP + 0.02), (0.065, 0.08, 0.02), 0.5, 0.6, n_lat=20, n_lon=48)
    add_superellipsoid(dark, (x0, 0, TOP + 0.002), (0.067, 0.082, 0.004), 0.3, 0.6, n_lat=10, n_lon=48)
    # Loop antenna: an outer and an inner ring facing the room, on a short stem.
    ring_centre = np.array([x0, 0, TOP + 0.04 + 0.072])
    add_lathe(chrome, [(0.006, TOP + 0.036), (0.006, TOP + 0.046), (0.004, TOP + 0.05)], (x0, 0, 0), segments=16, cap=True)
    add_torus(dark, ring_centre, 0.068, 0.0045, (1, 0, 0))
    add_torus(dark, ring_centre, 0.045, 0.003, (1, 0, 0))
    add_box(dark, ring_centre - [0, 0, 0.068], (0.01, 0.012, 0.012))
    # Telescoping rods: three sections each, splayed 34 degrees out and tipped 8 degrees back.
    for s in (1, -1):
        pivot = np.array([x0, s * 0.028, TOP + 0.036])
        add_superellipsoid(chrome, pivot, (0.01, 0.01, 0.01), 1.0, 1.0, n_lat=12, n_lon=16)
        direction = rot_y(np.radians(-8)) @ rot_x(-s * np.radians(34)) @ np.array([0, 0, 1.0])
        start, radius = pivot.copy(), 0.0042
        for length in (0.2, 0.2, 0.19):
            add_lathe(chrome, [(radius, 0.0), (radius, length)], start, axis=direction, segments=12, cap=True)
            add_lathe(chrome, [(radius + 0.0012, 0.0), (radius + 0.0012, 0.008)], start + direction * (length - 0.008),
                      axis=direction, segments=12, cap=True)   # collar at the top of each section
            start = start + direction * length
            radius *= 0.72
        add_superellipsoid(chrome, start, (0.0055, 0.0055, 0.0055), 1.0, 1.0, n_lat=10, n_lon=14)


SCALE = 1.2    # the set is built at the photo's proportions, then enlarged 20% for the stage


def build():
    meshes = {name: Mesh() for name in MATERIALS}
    cabinet(meshes)
    mask_and_screen(meshes)
    controls(meshes)
    legs(meshes)
    antenna(meshes)
    result = {}
    for name, m in meshes.items():
        v, f = m.arrays()
        result[name] = (v * SCALE, f)
    return result


if __name__ == '__main__':
    for name, (v, f) in build().items():
        print(f'{name}: {len(f)} triangles')
