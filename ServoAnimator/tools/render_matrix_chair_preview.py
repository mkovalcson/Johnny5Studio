"""Preview renders of the detailed Matrix Construct chair next to the current primitive chair.

Run with the CAD environment (it has VTK):
    ServoAnimator/tools/cad-bolts-env/Scripts/python.exe ServoAnimator/tools/render_matrix_chair_preview.py
Writes PNGs to ServoAnimator/DevelopmentArtifacts/Previews/matrix-chair-previews.
"""
import xml.etree.ElementTree as ET
import numpy as np
import vtk
from vtk.util.numpy_support import numpy_to_vtk, numpy_to_vtkIdTypeArray

from studio_paths import CONFIG_ROOT, preview_directory
import matrix_chair_model as chair

OUT = preview_directory('matrix-chair-previews')
BACKDROP = CONFIG_ROOT / 'Models/Scenery/MatrixConstruct/MatrixConstruct_backdrop.urdf'
OLD_COLOURS = {}


def polydata(vertices, faces):
    pts = vtk.vtkPoints(); pts.SetData(numpy_to_vtk(np.ascontiguousarray(vertices, dtype=np.float64), deep=True))
    cells = np.hstack([np.full((len(faces), 1), 3), faces]).astype(np.int64).ravel()
    ca = vtk.vtkCellArray(); ca.ImportLegacyFormat(numpy_to_vtkIdTypeArray(cells, deep=True))
    pd = vtk.vtkPolyData(); pd.SetPoints(pts); pd.SetPolys(ca)
    clean = vtk.vtkCleanPolyData(); clean.SetInputData(pd); clean.SetTolerance(1e-7)
    normals = vtk.vtkPolyDataNormals(); normals.SetInputConnection(clean.GetOutputPort())
    normals.SetFeatureAngle(70); normals.ConsistencyOn(); normals.SplittingOn(); normals.Update()
    return normals.GetOutput()


def actor(pd, rgb, specular=0.3, power=20, offset=(0, 0, 0)):
    m = vtk.vtkPolyDataMapper(); m.SetInputData(pd)
    a = vtk.vtkActor(); a.SetMapper(m); a.SetPosition(*offset)
    p = a.GetProperty(); p.SetColor(*rgb); p.SetSpecular(specular); p.SetSpecularPower(power)
    p.SetDiffuse(0.85); p.SetAmbient(0.18)
    return a


def new_chair_actors(offset=(0, 0, 0)):
    actors, total = [], 0
    for name, (v, f) in chair.build().items():
        rgb, spec, power = chair.MATERIALS[name]
        actors.append(actor(polydata(v, f), rgb, spec, power, offset)); total += len(f)
    return actors, total


def old_chair_actors(offset=(0, 0, 0)):
    """The current chair, rebuilt from the backdrop URDF primitives in the chair's own frame."""
    root = ET.parse(BACKDROP).getroot()
    colours = {m.get('name'): [float(c) for c in m.find('color').get('rgba').split()[:3]]
               for m in root.findall('material') if m.find('color') is not None}
    joints = {j.find('child').get('link'): j for j in root.findall('joint')}
    base = [float(c) for c in joints['backdrop_chair_left_base_link'].find('origin').get('xyz').split()]
    leg = [float(c) for c in joints['backdrop_chair_left_leg_0_link'].find('origin').get('xyz').split()]
    floor = leg[2] - 0.03
    yaw = None
    actors = []
    for link in root.findall('link'):
        name = link.get('name')
        if not name.startswith('backdrop_chair_left_'):
            continue
        vis = link.find('visual'); geom = vis.find('geometry')[0]
        o = vis.find('origin'); rpy = [float(c) for c in o.get('rpy').split()] if o is not None else [0, 0, 0]
        if yaw is None and name.endswith('base_link'):
            yaw = rpy[2]
        xyz = [float(c) for c in joints[name].find('origin').get('xyz').split()]
        if geom.tag == 'box':
            src = vtk.vtkCubeSource(); sx, sy, sz = (float(c) for c in geom.get('size').split())
            src.SetXLength(sx); src.SetYLength(sy); src.SetZLength(sz); pre = np.eye(3)
        elif geom.tag == 'cylinder':
            src = vtk.vtkCylinderSource(); src.SetRadius(float(geom.get('radius'))); src.SetHeight(float(geom.get('length')))
            src.SetResolution(40); pre = chair.rot_x(np.pi / 2)        # VTK cylinders run along Y, URDF along Z
        else:
            src = vtk.vtkSphereSource(); src.SetRadius(float(geom.get('radius'))); src.SetThetaResolution(16); src.SetPhiResolution(12); pre = np.eye(3)
        r = chair.rot_z(rpy[2]) @ chair.rot_y(rpy[1]) @ chair.rot_x(rpy[0]) @ pre
        actors.append((src, r, np.array(xyz), colours[vis.find('material').get('name')]))
    # World -> chair frame: undo the chair's yaw about its base, floor at z = 0.
    to_local = chair.rot_z(-yaw)
    result = []
    for src, r, xyz, rgb in actors:
        m = np.eye(4); m[:3, :3] = to_local @ r
        local = to_local @ (xyz - np.array([base[0], base[1], 0]))
        m[:3, 3] = local + np.array([0, 0, -floor]) + np.asarray(offset)
        mat = vtk.vtkMatrix4x4()
        for i in range(4):
            for j in range(4):
                mat.SetElement(i, j, m[i, j])
        mapper = vtk.vtkPolyDataMapper(); mapper.SetInputConnection(src.GetOutputPort())
        a = vtk.vtkActor(); a.SetMapper(mapper); a.SetUserMatrix(mat)
        p = a.GetProperty(); p.SetColor(*rgb); p.SetSpecular(0.3); p.SetSpecularPower(20); p.SetAmbient(0.18)
        result.append(a)
    return result


def floor_actor(cx=0.0, size=4.0):
    plane = vtk.vtkPlaneSource(); plane.SetOrigin(cx - size / 2, -size / 2, 0); plane.SetPoint1(cx + size / 2, -size / 2, 0)
    plane.SetPoint2(cx - size / 2, size / 2, 0); plane.SetResolution(16, 16)
    plane.Update()
    return actor(plane.GetOutput(), (0.72, 0.70, 0.64), 0.05, 5)


def wall_actor(x=-0.62, size=4.0):
    plane = vtk.vtkPlaneSource(); plane.SetOrigin(x, -size / 2, 0); plane.SetPoint1(x, size / 2, 0); plane.SetPoint2(x, -size / 2, 2.2)
    plane.Update()
    return actor(plane.GetOutput(), (0.62, 0.45, 0.28), 0.1, 8)


def render(actors, name, position, focal, scale=None, size=(1100, 1100), wall=True, view_angle=30):
    ren = vtk.vtkRenderer(); ren.SetBackground(0.16, 0.17, 0.18)
    for a in actors:
        ren.AddActor(a)
    ren.AddActor(floor_actor(cx=focal[0]))
    if wall:
        ren.AddActor(wall_actor())
    ren.RemoveAllLights()
    for pos, intensity in (((2.5, -1.5, 3.0), 0.85), ((2.0, 2.5, 1.6), 0.35), ((-1.5, 0.5, 2.5), 0.25)):
        light = vtk.vtkLight(); light.SetPosition(*pos); light.SetFocalPoint(0, 0, 0.5); light.SetIntensity(intensity)
        ren.AddLight(light)
    win = vtk.vtkRenderWindow(); win.SetOffScreenRendering(1); win.SetSize(*size); win.AddRenderer(ren); win.SetMultiSamples(8)
    cam = ren.GetActiveCamera(); cam.SetPosition(*position); cam.SetFocalPoint(*focal); cam.SetViewUp(0, 0, 1); cam.SetViewAngle(view_angle)
    if scale:
        cam.ParallelProjectionOn(); cam.SetParallelScale(scale)
    ren.ResetCameraClippingRange()
    win.Render()
    grab = vtk.vtkWindowToImageFilter(); grab.SetInput(win); grab.Update()
    writer = vtk.vtkPNGWriter(); writer.SetFileName(str(OUT / name)); writer.SetInputConnection(grab.GetOutputPort()); writer.Write()
    return OUT / name


if __name__ == '__main__':
    new, triangles = new_chair_actors()
    print(f'new chair: {triangles} triangles')
    written = [
        render(new, 'chair-photo-angle.png', (2.9, -1.1, 1.75), (0.05, 0, 0.6)),
        render(new, 'chair-front.png', (3.0, 0, 0.68), (0, 0, 0.64), scale=0.70, wall=False),
        render(new, 'chair-side.png', (0.0, -3.0, 0.68), (0, 0, 0.64), scale=0.70, wall=False),
        render(new, 'chair-rear-three-quarter.png', (-2.1, 1.85, 1.7), (0, 0, 0.6), wall=False),
        render(new, 'chair-arm-detail.png', (1.25, -0.80, 0.85), (0.42, -0.36, 0.42), view_angle=26),
        render(new, 'chair-cushion-edge.png', (1.6, -0.9, 1.0), (0.3, -0.1, 0.45), view_angle=22),
        render(new, 'chair-wing-front.png', (1.9, -0.55, 1.35), (-0.15, 0.2, 0.95), view_angle=24),
        render(new, 'chair-rear-legs.png', (-1.3, -1.2, 0.45), (-0.2, -0.1, 0.12), view_angle=30, wall=False),
        render(new, 'chair-lion-head.png', (1.30, -0.55, 0.80), (0.43, -0.372, 0.60), view_angle=14),
    ]
    old = old_chair_actors(offset=(0, -1.0, 0))
    new_side, _ = new_chair_actors(offset=(0, 0.0, 0))
    written.append(render(old + new_side, 'chair-current-vs-new.png', (2.9, -1.8, 1.7), (0, -0.5, 0.58), size=(1600, 1000), wall=False))
    for p in written:
        print(p)
