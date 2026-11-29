"""Robot selection for portable Studio releases."""
import json
from pathlib import PurePosixPath

ROBOT = PurePosixPath('Models/Robots/Johnny5Mix/johnny5_head.urdf')


def is_robot_path(value):
    relative = '/' + value.replace(chr(92), '/').casefold().lstrip('/')
    return '/models/robots/' in relative or relative.endswith('/models/johnny5_head.urdf')


def release_references(value, key=''):
    """Retarget packaged robot references, including embedded scene settings."""
    if isinstance(value, dict):
        if key.casefold() == 'framing':
            value = {name.replace(chr(92), '/'): item for name, item in value.items()
                     if name.replace(chr(92), '/').casefold() == str(ROBOT).casefold()}
        return {name: release_references(item, name) for name, item in value.items()}
    if isinstance(value, list):
        return [release_references(item, key) for item in value]
    if isinstance(value, str):
        if key.casefold() in ('modelfile', 'robotmodelfile', 'robot') and is_robot_path(value):
            return str(ROBOT)
        if value.lstrip().startswith(('{', '[')):
            try:
                settings = json.loads(value)
            except json.JSONDecodeError:
                return value
            adjusted = release_references(settings)
            if adjusted != settings:
                return json.dumps(adjusted, ensure_ascii=False)
    return value


def release_model_settings(data):
    data = release_references(data)
    data.update(ActiveSceneFile='', ModelFile=str(ROBOT))
    return data


def copy_release_settings(source, target):
    original = source.read_text(encoding='utf-8-sig')
    settings = json.loads(original)
    if source.name.casefold() == 'urdfmodelsettings.json':
        adjusted = release_model_settings(settings)
    else:
        adjusted = release_references(settings)
    if settings != adjusted:
        target.write_text(json.dumps(adjusted, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    else:
        target.write_bytes(source.read_bytes())
