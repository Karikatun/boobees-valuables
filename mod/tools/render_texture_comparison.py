"""Render the actual meshes/maps in two release ZIPs with identical studio settings.

Run inside Blender. FFmpeg only assembles/labells the unretouched render panels.
These are Blender material previews, not Unity/DXT or in-game screenshots.
"""
import argparse
import hashlib
import io
import json
import math
import struct
import subprocess
import sys
import zipfile
from pathlib import Path

import bpy
from mathutils import Vector

ASSETS = {
    '01-honey-tin': ('HONEY TIN', (0, -.14, -.02), .95),
    '03-hive-radio': ('HIVE RADIO', (-.025, -.10, -.04), .85),
    '04-honeycomb-lantern': ('HONEYCOMB LANTERN', (0, -.07, -.055), .9),
    '05-boo-globe': ('SNOW GLOBE', (0, -.07, -.12), .9),
    '06-cast-iron-boobee': ('CAST-IRON BOO-BEE', (0, -.40, .08), .85),
}

def unpack(stream, fmt):
    return struct.unpack('<' + fmt, stream.read(struct.calcsize('<' + fmt)))

def text(stream):
    return stream.read(unpack(stream, 'H')[0]).decode('utf-8')

def image(path, noncolor=False):
    im = bpy.data.images.load(str(path), check_existing=True)
    im.colorspace_settings.name = 'Non-Color' if noncolor else 'sRGB'
    return im

def make_material(record, folder, lantern, label):
    textured, r, g, b, alpha, roughness, metallic = record
    mat = bpy.data.materials.new(label)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = (r, g, b, 1)
    shader.inputs['Roughness'].default_value = roughness
    shader.inputs['Metallic'].default_value = metallic
    shader.inputs['Alpha'].default_value = alpha
    if textured:
        color = nodes.new('ShaderNodeTexImage')
        color.image = image(folder / 'color.png')
        links.new(color.outputs['Color'], shader.inputs['Base Color'])
        packed = nodes.new('ShaderNodeTexImage')
        packed.image = image(folder / 'metal.png', True)
        split = nodes.new('ShaderNodeSeparateColor')
        links.new(packed.outputs['Color'], split.inputs['Color'])
        links.new(split.outputs['Red'], shader.inputs['Metallic'])
        invert = nodes.new('ShaderNodeMath')
        invert.operation = 'SUBTRACT'
        invert.inputs[0].default_value = 1
        links.new(packed.outputs['Alpha'], invert.inputs[1])
        links.new(invert.outputs[0], shader.inputs['Roughness'])
        normal = nodes.new('ShaderNodeTexImage')
        normal.image = image(folder / 'normal.png', True)
        bump = nodes.new('ShaderNodeNormalMap')
        bump.inputs['Strength'].default_value = .85
        links.new(normal.outputs['Color'], bump.inputs['Color'])
        links.new(bump.outputs['Normal'], shader.inputs['Normal'])
        if lantern:
            emission = nodes.new('ShaderNodeTexImage')
            emission.image = image(folder / 'emission.png')
            tint = nodes.new('ShaderNodeMixRGB')
            tint.blend_type = 'MULTIPLY'
            tint.inputs[0].default_value = 1
            tint.inputs[2].default_value = (.75, .56, .34, 1)
            links.new(emission.outputs['Color'], tint.inputs[1])
            links.new(tint.outputs[0], shader.inputs['Emission Color'])
            shader.inputs['Emission Strength'].default_value = 1
    if alpha < .999:
        mat.surface_render_method = 'DITHERED'
    return mat

def load_model(folder, asset):
    data = (folder / 'model.bvb').read_bytes()
    stream = io.BytesIO(data)
    assert stream.read(4) == b'BVB1'
    sx, sy, sz, count = unpack(stream, '3fH')
    objects = []
    scale = 1.6 / max(sx, sy, sz)
    for part in range(count):
        name = text(stream)
        nmaterials = unpack(stream, 'H')[0]
        mats = [make_material(unpack(stream, 'B6f'), folder,
                              asset == '04-honeycomb-lantern', f'{name} | {i}')
                for i in range(nmaterials)]
        nvertices = unpack(stream, 'i')[0]
        positions, normals, uv = [], [], []
        for _ in range(nvertices):
            x, y, z, nx, ny, nz, u, v = unpack(stream, '8f')
            # Undo the exporter's axis swap and triangle winding change.
            positions.append((x, z, y))
            normals.append((nx, nz, ny))
            uv.append((u, v))
        faces, material_indices = [], []
        for material_index in range(nmaterials):
            length = unpack(stream, 'i')[0]
            indices = unpack(stream, f'{length}i')
            for i in range(0, length, 3):
                faces.append((indices[i], indices[i+2], indices[i+1]))
                material_indices.append(material_index)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(positions, [], faces)
        mesh.update()
        layer = mesh.uv_layers.new(name='UVMap')
        for loop in mesh.loops:
            layer.data[loop.index].uv = uv[loop.vertex_index]
        for mat in mats:
            mesh.materials.append(mat)
        for polygon, material_index in zip(mesh.polygons, material_indices):
            polygon.material_index = material_index
            polygon.use_smooth = True
        mesh.normals_split_custom_set_from_vertices(normals)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.scale = (scale, scale, scale)
        objects.append(obj)
    assert stream.tell() == len(data)
    return scale, sy * scale

def point_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat('-Z', 'Y').to_euler()

def area(name, location, energy, size, tint):
    data = bpy.data.lights.new(name, 'AREA')
    data.energy, data.size, data.color = energy, size, tint
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    point_at(obj, (0, 0, 0))

def setup_scene(folder, asset):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    scene.cycles.seed = 2718
    scene.cycles.use_animated_seed = False
    scene.cycles.use_denoising = False
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 12
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGB'
    scene.render.image_settings.color_depth = '8'
    scene.render.film_transparent = False
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.look = 'None'
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    world = bpy.data.worlds.new('Neutral studio')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs['Color'].default_value = (.11, .13, .17, 1)
    world.node_tree.nodes['Background'].inputs['Strength'].default_value = .45
    scene.world = world
    scale, height = load_model(folder, asset)
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -height/2-.006))
    floor = bpy.context.object
    floor.name = 'Studio floor'
    mat = bpy.data.materials.new('Neutral matte')
    mat.use_nodes = True
    mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.105, .12, .15, 1)
    mat.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = .8
    floor.data.materials.append(mat)
    area('Key', (-3, -4, 5), 500, 4, (1, .9, .78))
    area('Fill', (4, -2, 2), 220, 3, (.70, .83, 1))
    area('Rim', (1, 3, 3), 550, 3, (1, .84, .62))
    if asset == '04-honeycomb-lantern':
        data = bpy.data.lights.new('Warm local glow', 'POINT')
        data.energy = 1.8
        data.color = (1, .68, .36)
        data.shadow_soft_size = .035
        light = bpy.data.objects.new('Warm local glow', data)
        bpy.context.collection.objects.link(light)
        light.location = (0, 0, .02 * scale)
    camera_data = bpy.data.cameras.new('Comparison camera')
    camera = bpy.data.objects.new('Comparison camera', camera_data)
    bpy.context.collection.objects.link(camera)
    camera_data.type = 'ORTHO'
    scene.camera = camera
    return scene, camera, scale

def render(folder, asset, output, save_blend):
    scene, camera, scale = setup_scene(folder, asset)
    title, focus, detail_scale = ASSETS[asset]
    frames = []
    for view in ('full', 'detail'):
        target = Vector((0, 0, .015)) if view == 'full' else Vector(focus) * scale
        camera.location = target + Vector((2.7, -6, 2.0) if view == 'full' else (.45, -6, 1.35))
        point_at(camera, target)
        camera.data.ortho_scale = 2.05 if view == 'full' else detail_scale
        scene.render.resolution_x = 800
        scene.render.resolution_y = 800 if view == 'full' else 520
        scene.render.resolution_percentage = 100
        scene.render.filepath = str(output / f'{asset}-{view}.png')
        bpy.ops.render.render(write_still=True)
        frames.append({'view': view, 'cameraPosition': list(camera.location),
                       'target': list(target), 'orthoScale': camera.data.ortho_scale,
                       'size': [scene.render.resolution_x, scene.render.resolution_y],
                       'path': scene.render.filepath})
    if save_blend:
        for im in bpy.data.images:
            if im.source == 'FILE': im.pack()
        bpy.ops.wm.save_as_mainfile(filepath=str(output / f'{asset}-comparison.blend'))
    return frames

def compose(ffmpeg, output, asset):
    title = ASSETS[asset][0]
    old_size, new_size = ('2048', '1024') if asset == '06-cast-iron-boobee' else ('1024', '512')
    inputs = [output / version / f'{asset}-{view}.png'
              for view in ('full', 'detail') for version in ('before', 'after')]
    command = [str(ffmpeg), '-nostdin', '-hide_banner', '-loglevel', 'error']
    for path in inputs: command += ['-i', str(path)]
    font = 'C\\:/Windows/Fonts/arial.ttf'
    filters = []
    for i, label in enumerate((f'BEFORE | {old_size}px', f'AFTER | {new_size}px',
                               f'DETAIL BEFORE | {old_size}px', f'DETAIL AFTER | {new_size}px')):
        filters.append(f"[{i}:v]pad=iw:ih+42:0:42:color=0x17202B,drawtext=fontfile='{font}':text='{label}':fontcolor=white:fontsize=22:x=20:y=10[p{i}]")
    filters += ['[p0][p1]hstack=inputs=2[top]', '[p2][p3]hstack=inputs=2[bottom]',
                '[top][bottom]vstack=inputs=2[stack]',
                f"[stack]pad=iw:ih+52:0:52:color=0x101821,drawtext=fontfile='{font}':text='{title}':fontcolor=0xFFC76F:fontsize=28:x=20:y=10[out]"]
    command += ['-filter_complex_threads', '1', '-filter_complex', ';'.join(filters),
                '-map', '[out]', '-frames:v', '1', '-threads', '1', '-update', '1',
                str(output / f'{asset}-comparison.png')]
    subprocess.run(command, check=True)

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--before', required=True, type=Path)
    parser.add_argument('--after', required=True, type=Path)
    parser.add_argument('--output', required=True, type=Path)
    parser.add_argument('--ffmpeg', required=True, type=Path)
    parser.add_argument('--only', choices=list(ASSETS))
    parser.add_argument('--resume', action='store_true')
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    args.output.mkdir(parents=True, exist_ok=True)
    hashes = {}
    for version, archive in (('before', args.before), ('after', args.after)):
        hashes[version] = hashlib.sha256(archive.read_bytes()).hexdigest()
        with zipfile.ZipFile(archive) as z:
            for name in z.namelist():
                if name.startswith('plugins/BoobeesValuables/assets/'):
                    relative = Path(name).relative_to('plugins/BoobeesValuables/assets')
                    path = args.output / 'inputs' / version / relative
                    path.parent.mkdir(parents=True, exist_ok=True)
                    path.write_bytes(z.read(name))
        (args.output / version).mkdir(exist_ok=True)
    receipts = []
    for asset in ([args.only] if args.only else ASSETS):
        before_mesh = args.output / 'inputs/before' / asset / 'model.bvb'
        after_mesh = args.output / 'inputs/after' / asset / 'model.bvb'
        assert before_mesh.read_bytes() == after_mesh.read_bytes()
        prior_receipt = args.output / f'{asset}-render-receipt.json'
        resume = args.resume and prior_receipt.exists()
        if resume:
            prior = json.loads(prior_receipt.read_text())
            assert prior['packages'] == hashes and prior['samples'] == 48 and prior['seed'] == 2718
            views = prior['items'][0]['views']
            assert all(Path(frame['path']).exists() for frames in views.values() for frame in frames)
            print('REUSING VERIFIED FRAMES', asset, flush=True)
        else:
            views = {}
            for version in ('before', 'after'):
                print('RENDER', asset, version, flush=True)
                views[version] = render(args.output / 'inputs' / version / asset, asset,
                                        args.output / version, version == 'after')
        for a, b in zip(views['before'], views['after']):
            assert a['cameraPosition'] == b['cameraPosition'] and a['target'] == b['target']
            assert a['orthoScale'] == b['orthoScale'] and a['size'] == b['size']
        compose(args.ffmpeg, args.output, asset)
        receipts.append({'asset': asset, 'identicalMesh': True, 'views': views})
        (args.output / f'{asset}-receipt.json').write_text(json.dumps(receipts[-1], indent=2)+'\n')
    if not args.only:
        paths = [args.output / f'{asset}-comparison.png' for asset in list(ASSETS)[:4]]
        command = [str(args.ffmpeg), '-nostdin', '-hide_banner', '-loglevel', 'error']
        for path in paths: command += ['-i', str(path)]
        filters = [f'[{i}:v]scale=800:-1:flags=lanczos[p{i}]' for i in range(4)]
        filters += ['[p0][p1]hstack[a]', '[p2][p3]hstack[b]', '[a][b]vstack[out]']
        command += ['-filter_complex_threads', '1', '-filter_complex', ';'.join(filters),
                    '-map', '[out]', '-frames:v', '1', '-threads', '1', '-update', '1',
                    str(args.output / 'ordinary-items-comparison.png')]
        subprocess.run(command, check=True)
    report = {'blender': bpy.app.version_string, 'engine': 'Cycles CPU', 'samples': 48,
              'seed': 2718, 'denoising': False, 'gameLaunched': False, 'packages': hashes,
              'scope': 'Identical studio camera/light/material settings using exact packaged BVB meshes and PNG maps. Blender previews do not include Unity runtime texture compression or game lighting.',
              'items': receipts}
    (args.output / ('render-receipt.json' if not args.only else f'{args.only}-render-receipt.json')).write_text(json.dumps(report, indent=2)+'\n')
    print('COMPARISON COMPLETE', args.output, flush=True)

if __name__ == '__main__':
    main()
