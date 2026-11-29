"""Build MatrixConstruct_detailed.urdf: the Matrix Construct backdrop with its primitive props
replaced by detailed meshes:
  - the two leather chairs by the wingback chair from matrix_chair_model.py;
  - the television by the console set from matrix_tv_model.py.

Run with the CAD environment (it has VTK for decimation and the TV lettering):
    ServoAnimator/tools/cad-bolts-env/Scripts/python.exe ServoAnimator/tools/build_matrix_construct_detailed.py

Reads   Config/Models/Scenery/MatrixConstruct/MatrixConstruct_backdrop.urdf (unchanged)
Writes  Config/Models/Scenery/MatrixConstruct/MatrixConstruct_detailed.urdf
        Config/Models/Scenery/MatrixConstruct/Meshes/WingbackChair/chair_<material>.stl
        Config/Models/Scenery/MatrixConstruct/Meshes/ConsoleTV/<material>.stl
Existing outputs are copied to Archive/DesktopChanges/matrix-construct-detailed-<date>/ first.
Both chairs share one set of meshes (the editor caches a mesh by its file).
The editors shade STL per triangle; the budgets below keep the leather and carving dense enough
that this looks the same as smooth shading, even close up.
"""
import re
import shutil
from datetime import date

import numpy as np
import vtk
from vtk.util.numpy_support import numpy_to_vtk, numpy_to_vtkIdTypeArray, vtk_to_numpy

from studio_paths import ARCHIVE_ROOT, CONFIG_ROOT
import matrix_chair_model as chair
import matrix_tv_model as tv

SCENERY = CONFIG_ROOT / 'Models/Scenery/MatrixConstruct'
SOURCE = SCENERY / 'MatrixConstruct_backdrop.urdf'
TARGET = SCENERY / 'MatrixConstruct_detailed.urdf'

# Triangle budget per material (the full chair is about 300,000 triangles).
CHAIR_TARGETS = {'leather': 52000, 'wood_carved': 26000}


def decimate(vertices, faces, target):
    if len(faces) <= target:
        return vertices, faces
    pts = vtk.vtkPoints(); pts.SetData(numpy_to_vtk(np.ascontiguousarray(vertices, dtype=np.float64), deep=True))
    cells = np.hstack([np.full((len(faces), 1), 3), faces]).astype(np.int64).ravel()
    ca = vtk.vtkCellArray(); ca.ImportLegacyFormat(numpy_to_vtkIdTypeArray(cells, deep=True))
    pd = vtk.vtkPolyData(); pd.SetPoints(pts); pd.SetPolys(ca)
    clean = vtk.vtkCleanPolyData(); clean.SetInputData(pd); clean.SetTolerance(1e-7)
    dec = vtk.vtkQuadricDecimation(); dec.SetInputConnection(clean.GetOutputPort())
    dec.SetTargetReduction(1 - target / len(faces)); dec.VolumePreservationOn(); dec.Update()
    out = dec.GetOutput()
    v = vtk_to_numpy(out.GetPoints().GetData()).astype(float)
    conn = vtk_to_numpy(out.GetPolys().GetConnectivityArray()).reshape(-1, 3)
    return v, conn


def chair_placements(text):
    """(name, x, y, floor z, yaw) for each primitive chair in the source backdrop."""
    result = []
    for side in ('left', 'right'):
        base = re.search(rf'<link name="backdrop_chair_{side}_base_link">.*?rpy="0 0 (-?[\d.]+)"', text, re.S)
        joint = re.search(rf'<child link="backdrop_chair_{side}_base_link" />\s*<origin xyz="(-?[\d.]+) (-?[\d.]+) (-?[\d.]+)"', text)
        leg = re.search(rf'<child link="backdrop_chair_{side}_leg_0_link" />\s*<origin xyz="[^"]* [^"]* (-?[\d.]+)"', text)
        floor = float(leg.group(1)) - 0.03          # legs are 6 cm cylinders centred on their origin
        result.append((f'backdrop_chair_{side}', float(joint.group(1)), float(joint.group(2)), floor, float(base.group(1))))
    return result


def tv_placement(text):
    """The console set goes where the primitive TV cabinet stood, on the same floor, facing +X."""
    joint = re.search(r'<child link="backdrop_tv_cabinet_link" />\s*<origin xyz="(-?[\d.]+) (-?[\d.]+) (-?[\d.]+)"', text)
    leg = re.search(r'<child link="backdrop_tv_leg_0_link" />\s*<origin xyz="[^"]* [^"]* (-?[\d.]+)"', text)
    floor = float(leg.group(1)) - 0.09              # legs are 18 cm cylinders centred on their origin
    return [('backdrop_tv', float(joint.group(1)), float(joint.group(2)), floor, 0.0)]


def strip(text, prefix):
    text = re.sub(rf'\n  <link name="{prefix}[^"]*">.*?\n  </link>', '', text, flags=re.S)
    text = re.sub(rf'\n  <joint name="{prefix}[^"]*" type="fixed">.*?\n  </joint>', '', text, flags=re.S)
    assert f'"{prefix}' not in text, f'an old {prefix} element was left behind'
    return text


def backup_existing(folders):
    existing = [TARGET] if TARGET.exists() else []
    for folder in folders:
        existing += list(folder.glob('*.stl'))
    if not existing:
        return None
    archive = ARCHIVE_ROOT / f'matrix-construct-detailed-{date.today():%Y%m%d}'
    for p in existing:
        dest = archive / p.relative_to(SCENERY)
        dest.parent.mkdir(parents=True, exist_ok=True)
        if not dest.exists():
            shutil.copy2(p, dest)
    return archive


def export(parts, materials, folder, file_prefix, targets, material_prefix):
    """Write one STL per material; returns {material: mesh reference} and the triangle count."""
    folder.mkdir(parents=True, exist_ok=True)
    files, total = {}, 0
    for name, (v, f) in parts.items():
        if len(f) == 0:
            continue
        v, f = decimate(v, f, targets.get(name, len(f)))
        path = folder / f'{file_prefix}{name}.stl'
        chair.write_stl(path, v, f)
        files[name] = f'{folder.relative_to(SCENERY).as_posix()}/{path.name}'
        total += len(f)
        print(f'{path.name}: {len(f)} triangles')
    material_xml = ''.join(
        f'  <material name="{material_prefix}{name}"><color rgba="{rgb[0]:.3f} {rgb[1]:.3f} {rgb[2]:.3f} 1" /></material>\n'
        for name, (rgb, _, _) in materials.items() if name in files)
    return files, total, material_xml


def links(placements, files, material_prefix):
    blocks = []
    for prefix, x, y, floor, yaw in placements:
        for name, ref in files.items():
            short = name[len('tv_'):] if prefix == 'backdrop_tv' and name.startswith('tv_') else name
            link = f'{prefix}_{short}'
            blocks.append(
                f'  <link name="{link}_link">\n'
                f'    <visual name="{link}_visual">\n'
                f'      <origin xyz="0 0 0" rpy="0 0 0" />\n'
                f'      <geometry>\n'
                f'        <mesh filename="{ref}" scale="1 1 1" />\n'
                f'      </geometry>\n'
                f'      <material name="{material_prefix}{name}" />\n'
                f'    </visual>\n'
                f'  </link>\n'
                f'  <joint name="{link}_fixed" type="fixed">\n'
                f'    <parent link="backdrop_root_link" />\n'
                f'    <child link="{link}_link" />\n'
                f'    <origin xyz="{x:.6f} {y:.6f} {floor:.6f}" rpy="0 0 {yaw:.6f}" />\n'
                f'  </joint>\n')
    return blocks


def main():
    source = SOURCE.read_text(encoding='utf-8')
    chairs, sets = chair_placements(source), tv_placement(source)
    chair_dir, tv_dir = SCENERY / 'Meshes/WingbackChair', SCENERY / 'Meshes/ConsoleTV'
    backup = backup_existing([chair_dir, tv_dir])

    chair_files, chair_total, chair_materials = export(chair.build(), chair.MATERIALS, chair_dir, 'chair_',
                                                       CHAIR_TARGETS, 'backdrop_chair_')
    print(f'one chair: {chair_total} triangles')
    tv_files, tv_total, tv_materials = export(tv.build(), tv.MATERIALS, tv_dir, '', {}, 'backdrop_')
    print(f'television: {tv_total} triangles')

    blocks = ['  <!-- ==== Detailed wingback chairs (ServoAnimator/tools/matrix_chair_model.py) ==== -->\n', chair_materials]
    blocks += links(chairs, chair_files, 'backdrop_chair_')
    blocks += ['  <!-- ==== Console television (ServoAnimator/tools/matrix_tv_model.py) ==== -->\n', tv_materials]
    blocks += links(sets, tv_files, 'backdrop_')

    text = strip(strip(source, 'backdrop_chair_'), 'backdrop_tv_')
    text = text.replace('<robot name="johnny5_backdrop">', '<robot name="johnny5_backdrop_detailed">', 1)
    text = text.replace('</robot>', ''.join(blocks) + '</robot>')
    TARGET.write_text(text, encoding='utf-8')
    print(f'wrote {TARGET}')
    if backup:
        print(f'previous outputs backed up to {backup}')
    for p in chairs + sets:
        print('placed', p)


if __name__ == '__main__':
    main()
