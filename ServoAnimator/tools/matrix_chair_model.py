"""Detailed oxblood leather wingback chair for the Matrix Construct backdrop.

Built procedurally from the reference photo: diamond-tufted back with sunken buttons,
padded wings with welting, rolled arms, a loose seat cushion with piping, carved dark
wood arm fronts with lion heads, and turned legs. Units are metres in the chair's own frame: +X is the front, +Y the chair's
left, +Z up, origin on the floor under the middle of the seat.

build() returns {material: (vertices (N,3), triangles (M,3))}.
"""
import numpy as np

MATERIALS = {
    # name: (rgb, specular, specular power)
    'leather': ((0.36, 0.09, 0.12), 0.35, 22),
    'leather_welt': ((0.30, 0.07, 0.10), 0.35, 22),
    'leather_button': ((0.22, 0.05, 0.07), 0.30, 18),
    'wood_carved': ((0.17, 0.115, 0.08), 0.35, 18),
    'wood_leg': ((0.15, 0.09, 0.05), 0.30, 16),
}

WIDTH = 0.86          # overall, arm to arm
ARM_INNER = 0.30      # inner face of each arm (|y|)
ARM_OUTER = 0.43
ARM_CENTER = 0.365
FRONT = 0.40          # front face of the arms (leather); the carving sits in front of it
SEAT_TOP = 0.40       # top of the seat deck under the cushion
BACK_RECLINE = np.radians(8)
ARM_SETBACK = 0.20    # the arm front steps back by this much between the post top and the lion head
RAKE_BOTTOM, RAKE_TOP = 0.50, 0.62   # vertical below (the carved post) and above (head and roll front)
HEAD_Z = 0.652
REAR_LEG_X, REAR_LEG_Y = -0.308, 0.408  # top of each back leg, its outer faces flush with the chair's rear bottom corner
RAKE_SLOPE = ARM_SETBACK / (RAKE_TOP - RAKE_BOTTOM)


def rake_fraction(z):
    return np.clip((np.asarray(z) - RAKE_BOTTOM) / (RAKE_TOP - RAKE_BOTTOM), 0, 1)


def rake(points, weight=1.0):
    """Step arm-front geometry back over the sloped band above the carved post."""
    p = np.array(points, float)
    p[..., 0] -= ARM_SETBACK * rake_fraction(p[..., 2]) * weight
    return p


def rake_normal(z):
    """Outward normal of the arm front at height z (vertical, or tipped up on the slope)."""
    on_slope = RAKE_BOTTOM < z < RAKE_TOP
    n = np.array([1.0, 0, RAKE_SLOPE if on_slope else 0.0])
    return n / np.linalg.norm(n)


# ---------------------------------------------------------------- mesh helpers
class Mesh:
    def __init__(self):
        self.parts = []
        self.count = 0

    def add(self, vertices, faces):
        vertices = np.asarray(vertices, float).reshape(-1, 3)
        faces = np.asarray(faces, int).reshape(-1, 3)
        self.parts.append((vertices, faces + self.count))
        self.count += len(vertices)

    def add_grid(self, points, wrap_u=False, wrap_v=False):
        self.add(points.reshape(-1, 3), grid_faces(points.shape[0], points.shape[1], wrap_u, wrap_v))

    def arrays(self):
        if not self.parts:
            return np.zeros((0, 3)), np.zeros((0, 3), int)
        return np.vstack([p[0] for p in self.parts]), np.vstack([p[1] for p in self.parts])


def grid_faces(nu, nv, wrap_u=False, wrap_v=False):
    faces = []
    iu = nu if wrap_u else nu - 1
    iv = nv if wrap_v else nv - 1
    i, j = np.meshgrid(np.arange(iu), np.arange(iv), indexing='ij')
    i, j = i.ravel(), j.ravel()
    a = i * nv + j
    b = ((i + 1) % nu) * nv + j
    c = ((i + 1) % nu) * nv + (j + 1) % nv
    d = i * nv + (j + 1) % nv
    faces = np.concatenate([np.stack([a, b, c], 1), np.stack([a, c, d], 1)])
    return faces


def rot_x(a):
    c, s = np.cos(a), np.sin(a)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def rot_y(a):
    c, s = np.cos(a), np.sin(a)
    return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])


def rot_z(a):
    c, s = np.cos(a), np.sin(a)
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


def axis_to(direction):
    """Rotation taking +Z onto direction."""
    d = np.asarray(direction, float); d = d / np.linalg.norm(d)
    z = np.array([0, 0, 1.0])
    v = np.cross(z, d); s = np.linalg.norm(v); c = z @ d
    if s < 1e-9:
        return np.eye(3) if c > 0 else rot_x(np.pi)
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k * ((1 - c) / s ** 2)


def sq(c, e):
    return np.sign(c) * np.abs(c) ** e


def superellipsoid(radii, e_vertical, e_horizontal, n_lat=40, n_lon=64, displace=None):
    """Rounded box; returns a (n_lat, n_lon, 3) grid (wrap in lon). displace(p, unit) may move points."""
    lat = np.linspace(-np.pi / 2, np.pi / 2, n_lat)
    lon = np.linspace(-np.pi, np.pi, n_lon, endpoint=False)
    la, lo = np.meshgrid(lat, lon, indexing='ij')
    ux = sq(np.cos(la), e_vertical) * sq(np.cos(lo), e_horizontal)
    uy = sq(np.cos(la), e_vertical) * sq(np.sin(lo), e_horizontal)
    uz = sq(np.sin(la), e_vertical)
    unit = np.stack([ux, uy, uz], -1)
    p = unit * np.asarray(radii)
    if displace is not None:
        p = displace(p, unit)
    return p


def add_superellipsoid(mesh, center, radii, e1, e2, rotation=None, n_lat=40, n_lon=64, displace=None):
    p = superellipsoid(radii, e1, e2, n_lat, n_lon, displace)
    if rotation is not None:
        p = p @ np.asarray(rotation).T
    mesh.add_grid(p + np.asarray(center), wrap_v=True)


def lathe(profile, segments=24):
    """profile: list of (radius, z) from bottom to top; returns grid (len(profile), segments, 3)."""
    prof = np.asarray(profile, float)
    a = np.linspace(0, 2 * np.pi, segments, endpoint=False)
    r = prof[:, :1]; z = prof[:, 1:]
    return np.stack([r * np.cos(a), r * np.sin(a), np.repeat(z, segments, 1)], -1)


def add_lathe(mesh, profile, center, axis=(0, 0, 1), segments=24, cap=True):
    g = lathe(profile, segments) @ axis_to(axis).T + np.asarray(center)
    mesh.add_grid(g, wrap_v=True)
    if cap:
        prof = np.asarray(profile, float)
        for row, z in ((0, prof[0, 1]), (-1, prof[-1, 1])):
            if prof[row, 0] <= 1e-6:
                continue
            ring = g[row]
            centre = np.asarray(center) + axis_to(axis) @ np.array([0, 0, z])
            base = mesh.count
            mesh.add(np.vstack([ring, centre]), [[k, (k + 1) % len(ring), len(ring)] for k in range(len(ring))])


def resample(points, count, closed=False):
    """Catmull-Rom through points, evenly resampled by arc length."""
    pts = np.asarray(points, float)
    if closed:
        ext = np.vstack([pts[-1], pts, pts[0], pts[1]])
    else:
        ext = np.vstack([2 * pts[0] - pts[1], pts, 2 * pts[-1] - pts[-2]])
    dense = []
    for k in range(1, len(ext) - 2):
        p0, p1, p2, p3 = ext[k - 1], ext[k], ext[k + 1], ext[k + 2]
        for t in np.linspace(0, 1, 24, endpoint=False):
            t2, t3 = t * t, t * t * t
            dense.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    dense.append(pts[0] if closed else pts[-1])
    dense = np.asarray(dense)
    seg = np.linalg.norm(np.diff(dense, axis=0), axis=1)
    s = np.concatenate([[0], np.cumsum(seg)])
    target = np.linspace(0, s[-1], count, endpoint=not closed)
    return np.stack([np.interp(target, s, dense[:, i]) for i in range(dense.shape[1])], 1)


def add_tube(mesh, path, radius, segments=10, closed=False):
    """Tube along a path; radius may be a number or one value per path point."""
    path = np.asarray(path, float)
    n = len(path)
    radius = np.broadcast_to(np.asarray(radius, float), (n,))
    tangents = np.gradient(path, axis=0) if not closed else (np.roll(path, -1, 0) - np.roll(path, 1, 0))
    tangents /= np.linalg.norm(tangents, axis=1, keepdims=True) + 1e-12
    ref = np.array([0, 0, 1.0]) if abs(tangents[0, 2]) < 0.9 else np.array([1.0, 0, 0])
    normal = np.cross(tangents[0], ref); normal /= np.linalg.norm(normal)
    rings = []
    a = np.linspace(0, 2 * np.pi, segments, endpoint=False)
    for k in range(n):
        t = tangents[k]
        normal = normal - t * (normal @ t); normal /= np.linalg.norm(normal)
        binormal = np.cross(t, normal)
        rings.append(path[k] + radius[k] * (np.outer(np.cos(a), normal) + np.outer(np.sin(a), binormal)))
    mesh.add_grid(np.asarray(rings), wrap_u=closed, wrap_v=True)


def add_slab(mesh, front, back):
    """Closed solid between two (nu, nv, 3) grids with the same boundary topology."""
    mesh.add_grid(front)
    mesh.add_grid(back[:, ::-1])
    for edge in (lambda g: g[0, :], lambda g: g[-1, :], lambda g: g[:, 0], lambda g: g[:, -1]):
        strip = np.stack([edge(front), edge(back)], 0)
        mesh.add_grid(strip)


def wrinkles(points, amplitude=0.0015, seed=3):
    """Low-frequency leather wrinkles: a sum of plane waves, returned as a scalar per point."""
    rng = np.random.default_rng(seed)
    total = np.zeros(points.shape[:-1])
    for _ in range(7):
        d = rng.normal(size=3); d /= np.linalg.norm(d)
        k = rng.uniform(18, 55)
        total += np.sin(points @ d * k + rng.uniform(0, 6.3)) / 7
    return amplitude * total


def segment_distance(p, a, b):
    ab = b - a
    t = np.clip(((p - a) @ ab) / (ab @ ab), 0, 1)
    return np.linalg.norm(p - (a + t[..., None] * ab), axis=-1)


# ---------------------------------------------------------------- chair parts
def tufted_back(meshes):
    leather, buttons = meshes['leather'], meshes['leather_button']
    # The back runs on under the wings (no gap); the visible width between the wings is about +/-0.355 m.
    half_width, visible, height, thickness = 0.40, 0.355, 0.88, 0.15
    up = np.array([-np.sin(BACK_RECLINE), 0, np.cos(BACK_RECLINE)])
    normal = np.array([np.cos(BACK_RECLINE), 0, np.sin(BACK_RECLINE)])
    side = np.array([0, 1.0, 0])
    base = np.array([-0.205, 0, SEAT_TOP - 0.02])

    nu, nv = 150, 170
    s = np.linspace(-half_width, half_width, nu)
    arch = 0.075                                    # the top curves down this much towards the wings
    top = lambda x: height - arch * (np.asarray(x) / visible) ** 2
    S, Tn = np.meshgrid(s, np.linspace(0, 1, nv), indexing='ij')
    T = Tn * top(S)
    st = np.stack([S, T], -1)

    # Diamond tufting: staggered rows of buttons joined by diagonal creases.
    # Rows alternate four and three buttons; dy = dx / 2 makes square diamonds turned 45 degrees.
    rows, dx, dy, t0 = 12, 0.19, 0.095, 0.10
    tufts = []
    for j in range(rows):
        count = 4 if j % 2 == 0 else 3
        for x in (np.arange(count) - (count - 1) / 2) * dx:
            if t0 + j * dy <= top(x) - 0.06:
                tufts.append((x, t0 + j * dy, j))
    tufts = np.array(tufts)
    segments = []
    for a in tufts:
        for b in tufts:
            if b[2] == a[2] + 1 and abs(b[0] - a[0]) < dx * 0.6:
                segments.append((a[:2], b[:2]))
        if not any(b[2] == a[2] + 1 and abs(b[0] - a[0]) < dx * 0.6 for b in tufts):
            segments.append((a[:2], np.array([a[0], top(a[0]) + 0.05])))   # pleats up over the top
        if a[2] == 0:
            segments.append((a[:2], np.array([a[0], -0.05])))           # pleats down to the seat
    # Pillowed diamonds: the product of soft creases keeps the surface smooth between folds.
    fold = np.ones(S.shape)
    for a, b in segments:
        fold *= 1 - 0.82 * np.exp(-(segment_distance(st, a, b) / 0.03) ** 2)
    dbtn = np.full(S.shape, 1.0)
    for x, y, _ in tufts:
        dbtn = np.minimum(dbtn, np.hypot(S - x, T - y))
    puff = 0.026 * fold * (1 - np.exp(-(dbtn / 0.036) ** 2)) - 0.008 * np.exp(-(dbtn / 0.013) ** 2)

    # Rounded padded edges on the sides and the top.
    def rounded(distance, radius):
        e = np.clip(distance, 0, radius)
        return radius - np.sqrt(np.maximum(radius ** 2 - (radius - e) ** 2, 0))
    side_edge, top_edge = half_width - np.abs(S), top(S) - T
    edge = np.minimum(side_edge, top_edge)
    # A well-rounded top edge; the sides are nearly square because they run into the wings.
    rounding = np.maximum(rounded(top_edge, 0.075), rounded(side_edge, 0.015))
    depth = puff * np.clip(np.minimum(side_edge / 0.05, top_edge / 0.04), 0, 1) - rounding + 0.035
    front = base + S[..., None] * side + T[..., None] * up + depth[..., None] * normal
    back = base + S[..., None] * side + T[..., None] * up - (thickness - 0.035) * normal
    # Pull the back surface towards the front along the rounded edges so the slab closes smoothly.
    back = back + (rounding * 0.9)[..., None] * normal
    leather.add_grid(front)
    leather.add_grid(back[:, ::-1])
    for edge_rows in ((front[0], back[0]), (front[-1], back[-1]), (front[:, -1], back[:, -1]), (front[:, 0], back[:, 0])):
        leather.add_grid(np.stack(edge_rows, 0))

    # Buttons sit in the bottom of each dimple.
    for x, y, _ in tufts:
        p = base + x * side + y * up + (0.035 - 0.008 + 0.0015) * normal
        add_lathe(buttons, [(0.0, 0.0), (0.011, 0.0005), (0.0105, 0.004), (0.006, 0.0075), (0.0, 0.0085)],
                  p, axis=normal, segments=14, cap=False)
    return base, up, normal


def wing(meshes, sign):
    """Smooth padded wing (no piping) with rounded edges along the rear, top and front.

    Up from the rear (corner rounded, just under the back's top edge), over a level top, then the
    front edge runs nearly straight down and sits onto the top of the arm roll.
    """
    leather = meshes['leather']
    outline = resample([(-0.47, 1.07), (-0.465, 1.12), (-0.445, 1.145), (-0.40, 1.152), (-0.30, 1.152),
                        (-0.20, 1.145), (-0.12, 1.12), (-0.08, 1.085), (-0.065, 1.05), (-0.06, 0.97),
                        (-0.062, 0.88), (-0.066, 0.79), (-0.072, 0.72), (-0.078, 0.665)], 110)
    nu, nv = len(outline), 56
    bottom_x = np.linspace(-0.42, -0.078, nu)
    U, Tt = np.meshgrid(np.linspace(0, 1, nu), np.linspace(0, 1, nv), indexing='ij')
    x = bottom_x[:, None] * (1 - Tt) + outline[:, 0][:, None] * Tt
    z = 0.60 * (1 - Tt) + outline[:, 1][:, None] * Tt

    # Distance in from the outline (top and front) and from the rear edge, in metres.
    from_outline = (1 - Tt) * np.hypot(outline[:, 0] - bottom_x, outline[:, 1] - 0.60)[:, None]
    from_rear = np.hypot(x - x[:1], z - z[:1])
    radius = 0.045

    def round_edge(e):
        e = np.clip(e / radius, 0, 1)
        return np.sqrt(1 - (1 - e) ** 2)
    # Rounded on every edge that shows; only the bottom, buried in the arm, stays full thickness.
    from_end = np.hypot(x - x[-1:], z - z[-1:])
    roundness = round_edge(from_outline) * np.where(U < 0.5, round_edge(from_rear), round_edge(from_end))
    half = 0.04 * roundness
    centre_y = ARM_OUTER - 0.042
    bulge = 0.012 * roundness * np.sin(np.pi * np.clip(U * 1.4, 0, 1)) * np.sin(np.pi * np.clip(Tt, 0, 1) * 0.5 + np.pi * 0.25)
    # Outward roll, built into the wing's own surface (no separate bead, so there is no seam):
    # along the top and upper front the outer face swells into a full, rounded edge that rolls
    # outward, and the wing leans out slightly towards it. It eases out smoothly as the front edge
    # comes down to the arm and into the rear corner by the back.
    along_edge = np.clip((outline[:, 1] - 0.70) / 0.32, 0, 1)
    along_edge = along_edge * np.clip(np.linspace(0, 1, nu) / 0.10, 0, 1)
    along_edge = (along_edge * along_edge * (3 - 2 * along_edge))[:, None]   # smoothstep easing
    roll = 0.032 * along_edge
    # A rounded swell centred a little in from the edge; the edge itself rounds over it.
    swell = roll * np.exp(-((from_outline - 0.035) / 0.040) ** 2)
    edge_round = np.clip(from_outline / (radius + 1.2 * roll + 1e-9), 0, 1)
    edge_round = np.sqrt(1 - (1 - edge_round) ** 2)
    lean = 0.025 * along_edge * np.clip(1 - from_outline / 0.14, 0, 1) ** 2
    inner = np.stack([x, centre_y - half - bulge + lean, z], -1)
    inner[..., 1] += wrinkles(inner, 0.001, seed=11)
    outer = np.stack([x, centre_y + half + lean + swell * edge_round, z], -1)
    if sign < 0:
        inner[..., 1] *= -1; outer[..., 1] *= -1
    add_slab(leather, inner, outer)


def arm_profile():
    """Closed (y, z) outline of the right-hand (+Y) arm, inner face first."""
    pts = [(ARM_INNER, 0.13), (ARM_INNER - 0.004, 0.40), (ARM_INNER, 0.60)]
    cy, cz, r = 0.375, 0.615, 0.078
    for a in np.radians(np.linspace(172, -55, 40)):
        pts.append((cy + r * np.cos(a), cz + r * np.sin(a)))
    pts += [(ARM_OUTER - 0.002, 0.52), (ARM_OUTER, 0.30), (ARM_OUTER, 0.13)]
    return resample(pts, 120, closed=True)


def arm(meshes, sign):
    leather = meshes['leather']
    profile = arm_profile()
    xs = np.linspace(-0.33, FRONT, 70)
    centre_y, centre_z = 0.37, 0.40
    rings = []
    for x in xs:
        f = (x - xs[0]) / (xs[-1] - xs[0])
        swell = 1.0 + 0.05 * np.sin(np.pi * f) + 0.04 * f ** 4      # fuller towards the scroll front
        y = centre_y + (profile[:, 0] - centre_y) * swell
        z = centre_z + (profile[:, 1] - centre_z) * swell
        z = np.minimum(z, 0.13 + (z - 0.13))                     # keep the bottom on the deck
        rings.append(np.stack([np.full_like(y, x), y, np.maximum(z, 0.125)], -1))
    rings = np.asarray(rings)
    # Shear the arm so its front face leans back; the back end stays where it meets the chair back.
    rings = rake(rings, weight=((rings[..., 0] - xs[0]) / (xs[-1] - xs[0])))
    rings[..., 0] += wrinkles(rings, 0.0008, seed=5)
    rings[..., 1] += wrinkles(rings, 0.0012, seed=6)
    front_ring = rings[-1].copy()
    if sign < 0:
        rings[..., 1] *= -1; front_ring[:, 1] *= -1
    leather.add_grid(rings, wrap_v=True)
    # Front and back caps.
    for ring in (rings[0], front_ring):
        c = ring.mean(axis=0)
        leather.add(np.vstack([ring, c]), [[k, (k + 1) % len(ring), len(ring)] for k in range(len(ring))])


def lion_head(mesh, centre, radius=0.06):
    """Carved lion mask facing +X: a full ruffled mane round a flatter face with a strong muzzle."""
    n_lat, n_lon = 90, 140
    lat = np.linspace(-np.pi / 2, np.pi / 2, n_lat)
    lon = np.linspace(-np.pi, np.pi, n_lon, endpoint=False)
    la, lo = np.meshgrid(lat, lon, indexing='ij')
    d = np.stack([np.cos(la) * np.cos(lo), np.cos(la) * np.sin(lo), np.sin(la)], -1)   # +X faces forward
    theta = np.arccos(np.clip(d[..., 0], -1, 1))            # angle from the face direction
    phi = np.arctan2(d[..., 2], d[..., 1])                   # around the face
    rng = np.random.default_rng(21)

    def bump(direction, width, height):
        v = np.asarray(direction, float); v /= np.linalg.norm(v)
        ang = np.arccos(np.clip(d @ v, -1, 1))
        return height * np.exp(-(ang / width) ** 2)

    face_edge = np.radians(58)
    r = np.where(theta < face_edge, 0.92 + 0.06 * (theta / face_edge) ** 2, 0.98)
    # Mane: two rows of locks with uneven size, swept back from the face.
    locks = np.zeros(theta.shape)
    for row_theta, count, height, width in ((70, 20, 0.17, 11), (90, 24, 0.15, 12), (112, 22, 0.10, 12)):
        jitter = rng.uniform(-0.25, 0.25, count)
        size = rng.uniform(0.75, 1.15, count)
        for k in range(count):
            centre_phi = 2 * np.pi * (k + 0.5 * (row_theta == 88) + jitter[k]) / count
            dphi = np.angle(np.exp(1j * (phi - centre_phi)))
            locks = np.maximum(locks, height * size[k] * np.exp(-(dphi / (np.pi / count * 0.85)) ** 2
                                                                  - ((theta - np.radians(row_theta)) / np.radians(width)) ** 2))
    r += locks
    r += bump((1, 0, -0.40), 0.36, 0.34)          # muzzle
    r += bump((1, 0, -0.12), 0.13, 0.13)          # bridge and nose
    r += bump((1, 0, -0.30), 0.12, 0.08)          # nose pad
    r += bump((1, 0.2, -0.52), 0.20, 0.08) + bump((1, -0.2, -0.52), 0.20, 0.08)     # whisker pads
    r -= bump((1, 0, -0.78), 0.13, 0.10)          # open mouth
    r += bump((1, 0, -0.98), 0.16, 0.05)          # chin
    r += bump((1, 0.36, 0.30), 0.15, 0.12) + bump((1, -0.36, 0.30), 0.15, 0.12)     # brows
    r += bump((0.5, 0.75, 0.55), 0.17, 0.14) + bump((0.5, -0.75, 0.55), 0.17, 0.14)   # ears
    r -= bump((1, 0.38, 0.14), 0.12, 0.16) + bump((1, -0.38, 0.14), 0.12, 0.16)     # eye sockets
    r += bump((1, 0.38, 0.12), 0.06, 0.09) + bump((1, -0.38, 0.12), 0.06, 0.09)     # eyeballs
    r -= bump((1, 0, 0.45), 0.10, 0.04)           # furrow between the brows
    r -= bump((-1, 0, 0), 0.95, 0.40)             # flattened back, set into the arm
    p = d * (radius * r)[..., None]
    p[..., 0] *= 0.85                              # a mask, shallower than it is wide
    mesh.add_grid(p + np.asarray(centre), wrap_v=True)


def carved_arm_front(meshes, sign):
    """Dark wood arm front: an upright post over the leg, a sloped beam running back up the
    raked arm front, and the lion head on the front of the roll."""
    wood = meshes['wood_carved']
    y = sign * ARM_CENTER
    x0 = FRONT + 0.016
    # Upright post and its raised panels, up to the cap at the bend.
    add_superellipsoid(wood, (x0, y, 0.31), (0.017, 0.042, 0.19), 0.12, 0.25, n_lat=30, n_lon=40)
    for zc, hz in ((0.25, 0.085), (0.42, 0.045)):
        add_superellipsoid(wood, (x0 + 0.015, y, zc), (0.007, 0.027, hz), 0.15, 0.2, n_lat=20, n_lon=32)
        add_superellipsoid(wood, (x0 + 0.020, y, zc), (0.004, 0.017, hz - 0.018), 0.2, 0.2, n_lat=16, n_lon=24)
    for zc in (0.135, 0.355, 0.489):
        add_superellipsoid(wood, (x0 + 0.004, y, zc), (0.026, 0.050, 0.010), 0.4, 0.15, n_lat=16, n_lon=40)
    add_superellipsoid(wood, (x0 - 0.002, y, 0.118), (0.03, 0.052, 0.018), 0.15, 0.15, n_lat=16, n_lon=40)

    # Sloped beam: starts inside the top of the post and runs up and back to finish under the
    # lion's chin, so it joins both without covering the face.
    head_x = FRONT - ARM_SETBACK + 0.028
    start = np.array([x0, y, RAKE_BOTTOM - 0.02])
    end = np.array([head_x - 0.012, y, HEAD_Z - 0.05])
    along = (end - start) / np.linalg.norm(end - start)
    normal = np.array([-along[2], 0, along[0]]) * (1 if along[0] < 0 else -1)
    normal = normal if normal[0] > 0 else -normal
    frame = np.column_stack([along, np.cross(normal, along), normal])
    centre = (start + end) / 2
    half_length = np.linalg.norm(end - start) / 2
    add_superellipsoid(wood, centre, (half_length, 0.042, 0.017), 0.12, 0.25, rotation=frame, n_lat=30, n_lon=48)
    add_superellipsoid(wood, centre + normal * 0.014, (half_length - 0.04, 0.026, 0.006), 0.15, 0.2,
                       rotation=frame, n_lat=20, n_lon=32)
    add_superellipsoid(wood, centre + normal * 0.018, (half_length - 0.055, 0.016, 0.004), 0.2, 0.2,
                       rotation=frame, n_lat=16, n_lon=24)

    # Acanthus collar where the beam meets the head.
    def leaves(p, unit):
        a = np.arctan2(unit[..., 1], unit[..., 0])
        return p * (1 + 0.18 * np.maximum(np.cos(9 * a), 0) * (1 - np.abs(unit[..., 2])))[..., None]
    add_superellipsoid(wood, (head_x - 0.012, y, HEAD_Z - 0.048), (0.03, 0.05, 0.02), 0.6, 1.0,
                       n_lat=20, n_lon=72, displace=leaves)
    lion_head(wood, (head_x, sign * 0.372, HEAD_Z))


def seat(meshes):
    leather, welt = meshes['leather'], meshes['leather_welt']

    # Seat deck and front apron (under the cushion, between the arms).
    def apron(p, unit):
        q = p.copy()
        q[..., 0] += 0.012 * np.clip(unit[..., 0], 0, 1) * (1 - unit[..., 2] ** 2) * (1 - unit[..., 1] ** 2)
        return q
    add_superellipsoid(leather, (0.015, 0, 0.265), (0.38, 0.305, 0.14), 0.18, 0.12, n_lat=30, n_lon=80, displace=apron)

    # Loose cushion with a crowned top and a slight front roll.
    cx, cz, rx, ry, rz = 0.085, 0.47, 0.32, 0.297, 0.07

    def crown(p, unit):
        q = p.copy()
        top = np.clip(unit[..., 2], 0, 1)
        q[..., 2] += 0.02 * top * (1 - unit[..., 0] ** 2) * (1 - unit[..., 1] ** 4)
        q[..., 2] -= 0.008 * top * np.exp(-((unit[..., 0] + 0.2) / 0.4) ** 2) * (1 - unit[..., 1] ** 2)  # sat-in
        q[..., 0] += 0.01 * np.clip(unit[..., 0], 0, 1) * (1 - unit[..., 2] ** 2)
        q += wrinkles(q + np.array([cx, 0, cz]), 0.0012, seed=9)[..., None] * unit
        return q
    add_superellipsoid(leather, (cx, 0, cz), (rx, ry, rz), 0.22, 0.12, n_lat=46, n_lon=120, displace=crown)
    # Piping round the top and bottom edges of the cushion.
    lon = np.linspace(-np.pi, np.pi, 160, endpoint=False)
    for zsign in (1, -1):
        lat = zsign * np.radians(26)          # on the rounded edge where top meets side
        u = np.stack([sq(np.cos(lat), 0.22) * sq(np.cos(lon), 0.12), sq(np.cos(lat), 0.22) * sq(np.sin(lon), 0.12),
                      np.full_like(lon, sq(np.sin(lat), 0.22))], -1)
        p = crown(u * np.array([rx, ry, rz]), u) + np.array([cx, 0, cz])
        p[:, :2] *= 1.006
        add_tube(welt, p, 0.0055, segments=8, closed=True)


def outside_back(meshes, base, up, normal):
    """Plain leather panel across the rear and the welt along the back's top edge."""
    leather, welt = meshes['leather'], meshes['leather_welt']
    centre = base + up * 0.31 - normal * 0.125
    add_superellipsoid(leather, centre, (0.028, 0.432, 0.51), 0.35, 0.12,
                       rotation=rot_y(-BACK_RECLINE), n_lat=40, n_lon=64)


def square_leg(mesh, foot, top_z, foot_half, top_half, rake, rounding=0.18, rows=12, segments=48):
    """Plain square leg, tapering to the floor and raked so the foot sits further back.

    Cross sections are superellipses (rounding near 0 is a sharp square); the leg is capped at the
    floor and runs up into the chair's underside.
    """
    t = np.linspace(0, 1, rows)
    a = np.linspace(-np.pi, np.pi, segments, endpoint=False)
    unit = np.stack([sq(np.cos(a), rounding), sq(np.sin(a), rounding)], -1)
    grid = []
    for f in t:
        half = foot_half + (top_half - foot_half) * f
        centre = np.array([foot[0] + rake * f, foot[1], top_z * f])
        grid.append(np.column_stack([centre[0] + half * unit[:, 0], centre[1] + half * unit[:, 1],
                                     np.full(segments, centre[2])]))
    grid = np.asarray(grid)
    mesh.add_grid(grid, wrap_v=True)
    ring = grid[0]
    mesh.add(np.vstack([ring, [foot[0], foot[1], 0.0]]),
             [[(k + 1) % segments, k, segments] for k in range(segments)])


def legs(meshes):
    wood = meshes['wood_leg']
    # Front legs: turned, under the carved posts.
    turned = [(0.0, 0.0), (0.016, 0.0), (0.018, 0.006), (0.016, 0.012), (0.024, 0.026), (0.03, 0.045),
              (0.027, 0.062), (0.018, 0.072), (0.022, 0.08), (0.026, 0.088), (0.02, 0.094), (0.02, 0.106), (0.0, 0.106)]
    for s in (1, -1):
        add_lathe(wood, turned, (FRONT + 0.014, s * ARM_CENTER, 0), segments=28, cap=False)
        # Back legs: plain, nearly square posts at the rear corners (flush with the side and back), tapering slightly
        # to the floor and raked back so the foot sits behind the top.
        square_leg(wood, (REAR_LEG_X - 0.014, s * REAR_LEG_Y), 0.135, 0.016, 0.020, rake=0.014)

def build():
    meshes = {name: Mesh() for name in MATERIALS}
    base, up, normal = tufted_back(meshes)
    outside_back(meshes, base, up, normal)
    seat(meshes)
    for sign in (1, -1):
        wing(meshes, sign)
        arm(meshes, sign)
        carved_arm_front(meshes, sign)
    legs(meshes)
    return {name: m.arrays() for name, m in meshes.items()}


def write_stl(path, vertices, faces):
    tri = vertices[faces]
    n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-20
    data = np.zeros(len(faces), dtype=[('n', '<f4', 3), ('v', '<f4', (3, 3)), ('a', '<u2')])
    data['n'] = n; data['v'] = tri
    with open(path, 'wb') as f:
        f.write(b'Matrix Construct wingback chair'.ljust(80, b' '))
        f.write(np.uint32(len(faces)).tobytes())
        f.write(data.tobytes())


if __name__ == '__main__':
    parts = build()
    for name, (v, f) in parts.items():
        print(f'{name}: {len(v)} vertices, {len(f)} triangles')
