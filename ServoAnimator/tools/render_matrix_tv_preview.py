"""Preview renders of the console television next to the current primitive backdrop TV.

Run with the CAD environment (it has VTK):
    ServoAnimator/tools/cad-bolts-env/Scripts/python.exe ServoAnimator/tools/render_matrix_tv_preview.py
Writes PNGs to ServoAnimator/DevelopmentArtifacts/Previews/matrix-tv-previews.
"""
import xml.etree.ElementTree as ET
import numpy as np
import vtk

from studio_paths import CONFIG_ROOT, preview_directory
import render_matrix_chair_preview as preview
import matrix_chair_model as chair
import matrix_tv_model as tv

preview.OUT = preview_directory('matrix-tv-previews')
BACKDROP = CONFIG_ROOT / 'Models/Scenery/MatrixConstruct/MatrixConstruct_backdrop.urdf'   # the original, primitive TV


def new_tv_actors(offset=(0, 0, 0)):
    actors, total = [], 0
    for name, (v, f) in tv.build().items():
        if len(f) == 0:
            continue
        rgb, spec, power = tv.MATERIALS[name]
        actors.append(preview.actor(preview.polydata(v, f), rgb, spec, power, offset)); total += len(f)
    return actors, total


def old_tv_actors(offset=(0, 0, 0)):
    """The current TV from the backdrop URDF, moved so its cabinet is centred on the origin."""
    root = ET.parse(BACKDROP).getroot()
    colours = {m.get('name'): [float(c) for c in m.find('color').get('rgba').split()[:3]]
               for m in root.findall('material') if m.find('color') is not None}
    joints = {j.find('child').get('link'): j for j in root.findall('joint')}
    centre = [float(c) for c in joints['backdrop_tv_cabinet_link'].find('origin').get('xyz').split()]
    shift = np.array([-centre[0], -centre[1], 1.078381]) + np.asarray(offset)
    result = []
    for link in root.findall('link'):
        name = link.get('name')
        if not name.startswith('backdrop_tv_'):
            continue
        vis = link.find('visual'); geom = vis.find('geometry')[0]
        o = vis.find('origin'); rpy = [float(c) for c in o.get('rpy').split()] if o is not None else [0, 0, 0]
        xyz = np.array([float(c) for c in joints[name].find('origin').get('xyz').split()])
        if geom.tag == 'box':
            src = vtk.vtkCubeSource(); sx, sy, sz = (float(c) for c in geom.get('size').split())
            src.SetXLength(sx); src.SetYLength(sy); src.SetZLength(sz); pre = np.eye(3)
        elif geom.tag == 'cylinder':
            src = vtk.vtkCylinderSource(); src.SetRadius(float(geom.get('radius'))); src.SetHeight(float(geom.get('length')))
            src.SetResolution(40); pre = chair.rot_x(np.pi / 2)
        else:
            src = vtk.vtkSphereSource(); src.SetRadius(float(geom.get('radius'))); pre = np.eye(3)
        m = np.eye(4); m[:3, :3] = chair.rot_z(rpy[2]) @ chair.rot_y(rpy[1]) @ chair.rot_x(rpy[0]) @ pre
        m[:3, 3] = xyz + shift
        mat = vtk.vtkMatrix4x4()
        for i in range(4):
            for j in range(4):
                mat.SetElement(i, j, m[i, j])
        mapper = vtk.vtkPolyDataMapper(); mapper.SetInputConnection(src.GetOutputPort())
        a = vtk.vtkActor(); a.SetMapper(mapper); a.SetUserMatrix(mat)
        p = a.GetProperty(); p.SetColor(*colours[vis.find('material').get('name')]); p.SetSpecular(0.3); p.SetAmbient(0.18)
        result.append(a)
    return result


if __name__ == '__main__':
    new, triangles = new_tv_actors()
    print(f'new TV: {triangles} triangles')
    written = [
        preview.render(new, 'tv-front.png', (3.0, 0, 0.85), (0, 0, 0.85), scale=0.90, wall=False),
        preview.render(new, 'tv-three-quarter.png', (2.6, 1.4, 1.6), (0, 0, 0.8)),
        preview.render(new, 'tv-side.png', (0, -3.0, 0.85), (0, 0, 0.85), scale=0.9, wall=False),
        preview.render(new, 'tv-controls.png', (1.1, 0.3, 0.6), (0.3, 0, 0.38), view_angle=26),
        preview.render(new, 'tv-screen.png', (1.3, -0.55, 0.95), (0.24, 0, 0.7), view_angle=28),
        preview.render(new, 'tv-antenna.png', (1.4, -0.7, 1.6), (0, 0, 1.25), view_angle=34, wall=False),
    ]
    old = old_tv_actors(offset=(0, 1.0, 0))
    written.append(preview.render(old + new, 'tv-current-vs-new.png', (3.4, 1.4, 1.6), (0, 0.5, 0.75),
                                  size=(1600, 1000), wall=False))
    for p in written:
        print(p)
