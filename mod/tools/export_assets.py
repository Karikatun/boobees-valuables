import argparse
import json
import shutil
import struct
import subprocess
import sys
from pathlib import Path

import bpy
import numpy as np

ASSETS = {
    "01-honey-tin": (0.32, 1500),
    "03-hive-radio": (0.40, 2000),
    "04-honeycomb-lantern": (0.23, 2500),
    "05-boo-globe": (0.25, 3500),
    "06-cast-iron-boobee": (1.40, 4000),
}

def pack(stream, fmt, *values):
    stream.write(struct.pack("<" + fmt, *values))


def label(stream, value):
    data = value.encode("utf-8")
    pack(stream, "H", len(data))
    stream.write(data)


def image_pixels(path, space):
    image = bpy.data.images.load(str(path))
    image.colorspace_settings.name = space
    width, height = image.size
    pixels = np.empty(len(image.pixels), dtype=np.float32)
    image.pixels.foreach_get(pixels)
    bpy.data.images.remove(image)
    return width, height, pixels.reshape((height, width, 4))


def write_image(path, pixels, space):
    rows, cols, _ = pixels.shape
    image = bpy.data.images.new(path.stem, width=cols, height=rows, alpha=True)
    image.colorspace_settings.name = space
    image.pixels.foreach_set(np.ascontiguousarray(pixels).ravel())
    image.filepath_raw = str(path)
    image.file_format = "PNG"
    image.save()
    bpy.data.images.remove(image)


def texture_maps(source, target, lantern):
    shutil.copyfile(source / "base_color.png", target / "color.png")
    shutil.copyfile(source / "normal.png", target / "normal.png")
    _, _, metal = image_pixels(source / "metallic.png", "Non-Color")
    _, _, rough = image_pixels(source / "roughness.png", "Non-Color")
    metal[:, :, 3] = 1 - rough[:, :, 0]
    write_image(target / "metal.png", metal, "Non-Color")
    if lantern:
        _, _, color = image_pixels(source / "base_color.png", "sRGB")
        mask = np.clip((color[:, :, 0] - .46) / .26, 0, 1)
        mask *= np.clip((color[:, :, 1] - color[:, :, 2] - .09) / .15, 0, 1)
        color[:, :, :3] *= mask[:, :, None]
        color[:, :, 3] = 1
        write_image(target / "emission.png", color, "sRGB")


def downsample_maps(asset, target, ffmpeg):
    resolution = 1024 if asset == "06-cast-iron-boobee" else 512
    for path in sorted(target.glob("*.png")):
        resized = path.with_suffix(".resized.png")
        subprocess.run([
            str(ffmpeg), "-nostdin", "-hide_banner", "-loglevel", "error", "-i", str(path),
            "-vf", f"scale={resolution}:{resolution}:flags=area", "-frames:v", "1", "-c:v", "png",
            "-compression_level", "9", "-threads", "1", "-update", "1", str(resized),
        ], check=True)
        resized.replace(path)


def material(stream, source):
    if source is None or not source.use_nodes:
        pack(stream, "B6f", 0, .5, .5, .5, 1, .6, 0)
        return
    shader = next(node for node in source.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    linked = shader.inputs["Base Color"].is_linked
    color = shader.inputs["Base Color"].default_value
    pack(stream, "B6f", linked, *color[:3],
         shader.inputs["Alpha"].default_value,
         shader.inputs["Roughness"].default_value,
         shader.inputs["Metallic"].default_value)


def convert_axis(v):
    return v.x, v.z, v.y


def export_meshes(asset, target, model_root):
    width, budget = ASSETS[asset]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(model_root / asset / (asset + ".fbx")), use_image_search=True)
    objects = sorted((obj for obj in bpy.context.scene.objects if obj.type == "MESH"),
                     key=lambda obj: obj.name)
    world = [obj.matrix_world @ v.co for obj in objects for v in obj.data.vertices]
    low = np.min(world, axis=0)
    high = np.max(world, axis=0)
    center = (low + high) / 2
    size = high - low
    scale = width / size[0]
    dim = size[[0, 2, 1]] * scale
    tri_total = 0
    with (target / "model.bvb").open("wb") as stream:
        stream.write(b"BVB1")
        pack(stream, "3fH", *dim, len(objects))
        for obj in objects:
            mesh = obj.data
            mesh.calc_loop_triangles()
            tri_total += len(mesh.loop_triangles)
            label(stream, obj.name)
            pack(stream, "H", len(mesh.materials))
            for m in mesh.materials:
                material(stream, m)
            corners = {}
            vertices = []
            groups = [[] for _ in range(len(mesh.materials))]
            normal_transform = obj.matrix_world.to_3x3().inverted().transposed()
            uv = mesh.uv_layers.active
            for triangle in mesh.loop_triangles:
                for loop in (triangle.loops[0], triangle.loops[2], triangle.loops[1]):
                    index = mesh.loops[loop].vertex_index
                    tex = tuple(uv.data[loop].uv) if uv else (0, 0)
                    normal = tuple((normal_transform @ mesh.corner_normals[loop].vector).normalized())
                    key = (index, tex, normal)
                    if key not in corners:
                        point = obj.matrix_world @ mesh.vertices[index].co
                        position = np.subtract(point, center)[[0, 2, 1]] * scale
                        corners[key] = len(vertices)
                        vertices.append((*position, normal[0], normal[2], normal[1], *tex))
                    groups[triangle.material_index].append(corners[key])
            pack(stream, "I", len(vertices))
            stream.write(np.asarray(vertices, dtype="<f4").tobytes())
            for group in groups:
                pack(stream, "I", len(group))
                stream.write(np.asarray(group, dtype="<u4").tobytes())
    if not 0 < tri_total <= budget:
        raise ValueError(f"{asset}: {tri_total} triangles, budget {budget}")
    points = (np.asarray(world) - center)[:, [0, 2, 1]] * scale
    # Named-height slices let collider tuning use real cross sections.
    bands = []
    for i in range(10):
        bottom = (i / 10 - .5) * dim[1]
        top = ((i + 1) / 10 - .5) * dim[1] + 1e-6
        section = points[(points[:, 1] >= bottom - 1e-6) & (points[:, 1] < top)]
        if len(section):
            bands.append({
                "band": i,
                "x": [round(float(section[:, 0].min()), 3), round(float(section[:, 0].max()), 3)],
                "z": [round(float(section[:, 2].min()), 3), round(float(section[:, 2].max()), 3)],
            })
    return {"id": asset, "size": list(dim), "triangles": tri_total, "bands": bands}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--ffmpeg", required=True, type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    models = args.root / "production" / "mesh-v1" / "models"
    selected_audio = args.root / "production" / "audio-preview" / "selected"
    args.output.mkdir(parents=True, exist_ok=True)
    report = []
    for asset in ASSETS:
        out = args.output / asset
        out.mkdir(exist_ok=True)
        report.append(export_meshes(asset, out, models))
        texture_maps(models / asset / (asset + "_textures"), out,
                     asset == "04-honeycomb-lantern")
        downsample_maps(asset, out, args.ffmpeg)
    for file in ("miel-pops-old-radio-full.wav", "lisa_ara_ara_normalized_lGdXcjK.mp3"):
        shutil.copyfile(selected_audio / file, args.output / file)
    (args.output.parent / "geometry.json").write_text(json.dumps(report, indent=2) + "\n")
    print("Exported five validated meshes and two audio sources.")


if __name__ == "__main__":
    main()
