using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace BoobeesValuables
{
    internal sealed class PropModel
    {
        internal readonly Vector3 Size;
        private readonly List<Part> parts;

        private PropModel(Vector3 size, List<Part> parts)
        {
            Size = size;
            this.parts = parts;
        }

        internal static PropModel Load(string folder, bool lantern, string? textureFolder = null)
        {
            var textures = new PropTextures(textureFolder ?? folder, lantern);
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(folder, "model.bvb")));
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "BVB1")
                throw new InvalidDataException("Invalid Boobees mesh header: " + folder);

            Vector3 size = ReadVector(reader);
            var parts = new List<Part>();
            int count = CheckCount(reader.ReadUInt16(), 1, 16, "parts");
            for (int n = 0; n < count; n++)
            {
                string name = Encoding.UTF8.GetString(reader.ReadBytes(CheckCount(reader.ReadUInt16(), 1, 400, "name")));
                int materialCount = CheckCount(reader.ReadUInt16(), 1, 20, "materials");
                var materials = new Material[materialCount];
                for (int i = 0; i < materialCount; i++)
                    materials[i] = textures.ReadMaterial(reader);

                int vertices = CheckCount(reader.ReadInt32(), 3, 64000, "vertices");
                var points = new Vector3[vertices];
                var normals = new Vector3[vertices];
                var uv = new Vector2[vertices];
                for (int i = 0; i < vertices; i++)
                {
                    points[i] = ReadVector(reader);
                    normals[i] = ReadVector(reader);
                    uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                }

                var mesh = new Mesh { name = "Boobees " + name };
                mesh.vertices = points;
                mesh.normals = normals;
                mesh.uv = uv;
                mesh.subMeshCount = materialCount;
                for (int i = 0; i < materialCount; i++)
                {
                    int length = CheckCount(reader.ReadInt32(), 0, 190000, "indices");
                    if (length % 3 != 0) throw new InvalidDataException("Non-triangular Boobees mesh.");
                    var indices = new int[length];
                    for (int j = 0; j < length; j++)
                        indices[j] = CheckCount(reader.ReadInt32(), 0, vertices - 1, "triangle index");
                    mesh.SetTriangles(indices, i, false);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                parts.Add(new Part(name, mesh, materials));
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Unexpected data after the Boobees mesh: " + folder);
            return new PropModel(size, parts);
        }

        internal void AddTo(Transform parent, int layer)
        {
            var visuals = new GameObject("Boobees Visuals") { layer = layer };
            visuals.transform.SetParent(parent, false);
            foreach (Part part in parts)
            {
                var child = new GameObject(part.Name) { layer = layer };
                child.transform.SetParent(visuals.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                child.AddComponent<MeshRenderer>().sharedMaterials = part.Materials;
            }
        }

        private static Vector3 ReadVector(BinaryReader reader) =>
            new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        private static int CheckCount(int value, int minimum, int maximum, string name)
        {
            if (value < minimum || value > maximum)
                throw new InvalidDataException("Invalid Boobees " + name + ": " + value);
            return value;
        }

        private sealed class Part
        {
            internal readonly string Name;
            internal readonly Mesh Mesh;
            internal readonly Material[] Materials;
            internal Part(string name, Mesh mesh, Material[] materials)
            {
                Name = name;
                Mesh = mesh;
                Materials = materials;
            }
        }
    }

    internal sealed class PropTextures
    {
        private readonly string folder;
        private readonly bool lantern;
        private Material? texturedMaterial;

        internal PropTextures(string folder, bool lantern)
        {
            this.folder = folder;
            this.lantern = lantern;
        }

        internal Material ReadMaterial(BinaryReader reader)
        {
            bool textured = reader.ReadByte() != 0;
            var color = new Color(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            float smoothness = 1f - reader.ReadSingle();
            float metallic = reader.ReadSingle();
            if (textured && texturedMaterial != null) return texturedMaterial;
            var shader = Shader.Find("Standard");
            if (!shader) throw new InvalidOperationException("Unity Standard shader is unavailable.");
            var material = new Material(shader) { name = "Boobees " + Path.GetFileName(folder) };
            material.color = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.gamma : color;
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (textured)
            {
                material.color = Color.white;
                material.SetTexture("_MainTex", LoadTexture("color.png", false));
                material.SetTexture("_MetallicGlossMap", LoadTexture("metal.png", true));
                material.SetFloat("_GlossMapScale", 1f);
                material.EnableKeyword("_METALLICGLOSSMAP");
                material.SetTexture("_BumpMap", LoadTexture("normal.png", true));
                material.SetFloat("_BumpScale", .85f);
                material.EnableKeyword("_NORMALMAP");
                if (lantern)
                {
                    material.SetTexture("_EmissionMap", LoadTexture("emission.png", false));
                    material.SetColor("_EmissionColor", new Color(.75f, .56f, .34f));
                    material.EnableKeyword("_EMISSION");
                }
                texturedMaterial = material;
            }
            if (color.a < .999f)
            {
                material.name += " | Glass";
                material.SetOverrideTag("RenderType", "Transparent");
                material.SetFloat("_Mode", 2);
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.EnableKeyword("_ALPHABLEND_ON");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            return material;
        }

        private Texture2D LoadTexture(string name, bool linear)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
            {
                name = Path.GetFileName(folder) + " " + name,
                anisoLevel = 2
            };
            if (!texture.LoadImage(File.ReadAllBytes(Path.Combine(folder, name)), false))
                throw new InvalidDataException("Cannot load Boobees texture: " + name);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                texture.Compress(false);
            texture.Apply(false, true);
            return texture;
        }
    }

    internal static class WaveAsset
    {
        internal static AudioClip LoadMonoPcm(string path, float gain=1f)
        {
            using var file = new BinaryReader(File.OpenRead(path));
            if (ReadId(file) != "RIFF") throw new InvalidDataException("Expected RIFF WAV: " + path);
            file.ReadUInt32();
            if (ReadId(file) != "WAVE") throw new InvalidDataException("Expected WAVE: " + path);
            int rate = 0;
            float[]? samples = null;
            while (file.BaseStream.Position + 8 <= file.BaseStream.Length)
            {
                string chunk = ReadId(file);
                uint length = file.ReadUInt32();
                long start = file.BaseStream.Position;
                long end = start + length;
                if (end > file.BaseStream.Length) throw new InvalidDataException("Truncated WAV: " + path);
                if (chunk == "fmt " && length >= 16)
                {
                    int codec = file.ReadUInt16();
                    int channels = file.ReadUInt16();
                    rate = file.ReadInt32();
                    file.ReadUInt32();
                    file.ReadUInt16();
                    if (codec != 1 || channels != 1 || file.ReadUInt16() != 16 || rate != 48000)
                        throw new InvalidDataException("Expected mono 48 kHz PCM16: " + path);
                }
                if (chunk == "data" && length > 0 && length % 2 == 0)
                {
                    samples = new float[length / 2];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = file.ReadInt16() / 32768f * gain;
                }
                file.BaseStream.Position = end + (length & 1);
            }
            if (rate == 0 || samples == null) throw new InvalidDataException("Incomplete WAV: " + path);
            AudioClip clip = AudioClip.Create(Path.GetFileNameWithoutExtension(path), samples.Length, 1, rate, false);
            if (!clip.SetData(samples, 0)) throw new InvalidDataException("Could not upload WAV: " + path);
            return clip;
        }

        private static string ReadId(BinaryReader file) => Encoding.ASCII.GetString(file.ReadBytes(4));
    }
}
