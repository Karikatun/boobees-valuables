using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using BoobeesValuables;
using UnityEngine;

internal static class PlacementTests
{
    private static readonly string[] Assets = { "01-honey-tin", "03-hive-radio", "04-honeycomb-lantern", "05-boo-globe", "06-cast-iron-boobee" };
    private static int Main(string[] args)
    {
        using var archive = ZipFile.OpenRead(args[0]);
        var rows = new List<object>();
        for (int item = 0; item < Assets.Length; item++)
        {
            string asset = Assets[item];
            var (size, mesh) = ReadModel(archive.GetEntry($"plugins/BoobeesValuables/assets/{asset}/model.bvb")!);
            Require((mesh.size - size).magnitude < .00001f && mesh.center.magnitude < .00001f, "BVB origin/header mismatch");
            var root = new GameObject(asset).transform;
            var visuals = new GameObject("Boobees Visuals").transform;
            visuals.SetParent(root, false);
            int count = PropColliders.Attach(asset, root, 0);
            Require(count == new[] { 10, 12, 10, 3, 14 }[item], "Collider count changed");
            string before = ShapeHash(root);
            Require(mesh.min.y < -.1f && mesh.min.z < -.09f, "Baseline spawn penetration was not reproduced");
            bool statue = item == 4;
            Require(!statue || (size.x > 1.25f && size.y > 1.5f), "Baseline Big mismatch was not reproduced");
            var type = statue ? ValuableVolume.Type.Wide : ValuableVolume.Type.Small;
            var offset = PropPlacement.Align(root, size, type, out Bounds content);
            string after = ShapeHash(root);
            Require(before == after, "A collider shape or its local pose changed");
            Near(visuals.localPosition, root.Find("Boobees Hitboxes").localPosition, "Visual/physics alignment");
            Near(offset, visuals.localPosition, "Visual offset");
            var envelope = PropPlacement.EnvelopeSize(type);
            Require(content.min.y >= .01f - .00001f && content.min.z >= -.00001f &&
                content.max.y <= envelope.y + .00001f && content.max.z <= envelope.z + .00001f &&
                content.min.x >= -envelope.x / 2 - .00001f && content.max.x <= envelope.x / 2 + .00001f, "Content outside spawn envelope");
            if (statue) Require(content.size.x <= 1.5f, "Statue exceeds owner's width limit");

            // Verify the existing contact skins independently using exact capsule segment bounds.
            Bounds physics = PhysicsBounds(root);
            Require(physics.min.y >= .01f - .00001f && physics.min.z >= -.00001f &&
                physics.max.y <= envelope.y + .00001f && physics.max.z <= envelope.z + .00001f &&
                physics.min.x >= -envelope.x / 2 - .00001f && physics.max.x <= envelope.x / 2 + .00001f,
                "Physical contact skins outside spawn envelope");
            var restored = new Bounds(content.center - offset, content.size);
            Require(restored.min.y < 0 && restored.min.z < 0, "Placement check is a no-op");
            rows.Add(new { asset, category = type.ToString(), colliders = count, shapeHash = after,
                colliderShapesAndLocalPosesUnchanged = true, baselinePlacementFailureReproduced = true,
                offset = V(offset), contentMin = V(content.min), contentMax = V(content.max),
                contactMin = V(physics.min), contactMax = V(physics.max), envelope = V(envelope) });
        }

        // Oversized content must be rejected rather than silently registered in an unsafe category.
        var bad = new GameObject("oversized").transform;
        new GameObject("Boobees Visuals").transform.SetParent(bad, false);
        new GameObject("Boobees Hitboxes").transform.SetParent(bad, false);
        bool rejected = false;
        try { PropPlacement.Align(bad, new Vector3(.6f, .3f, .3f), ValuableVolume.Type.Small, out _); }
        catch (InvalidDataException) { rejected = true; }
        Require(rejected, "Oversized valuable was not rejected");
        string json = JsonSerializer.Serialize(new { success = true, gameLaunched = false,
            scope = "Actual placement/collider C# with managed scene/math fixture and actual packaged BVB geometry; not Unity or PhysX execution",
            contactOffsetAssumptionMeters = .01, oversizeRejected = true, items = rows }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(args[1], json);
        Console.WriteLine(json);
        return 0;
    }

    private static (Vector3, Bounds) ReadModel(ZipArchiveEntry entry)
    {
        using var reader = new BinaryReader(entry.Open());
        Require(new string(reader.ReadChars(4)) == "BVB1", "Wrong mesh format");
        Vector3 size = ReadV(reader);
        Bounds? bounds = null;
        int parts = reader.ReadUInt16();
        for (int part = 0; part < parts; part++)
        {
            reader.ReadBytes(reader.ReadUInt16());
            int materials = reader.ReadUInt16();
            reader.ReadBytes(materials * 25);
            int vertices = reader.ReadInt32();
            for (int i = 0; i < vertices; i++)
            {
                Vector3 point = ReadV(reader);
                var b = bounds ?? new Bounds(point, Vector3.zero); b.Encapsulate(point); bounds = b;
                reader.ReadBytes(20);
            }
            for (int i = 0; i < materials; i++) reader.ReadBytes(reader.ReadInt32() * 4);
        }
        return (size, bounds!.Value);
    }
    private static Vector3 ReadV(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    private static float[] V(Vector3 v) => new[] { v.x, v.y, v.z };
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Near(Vector3 a, Vector3 b, string message) => Require((a - b).magnitude < .00001f, message);

    private static string ShapeHash(Transform root)
    {
        using var bytes = new MemoryStream();
        using var w = new BinaryWriter(bytes);
        foreach (Collider c in root.Find("Boobees Hitboxes").GetComponentsInChildren<Collider>(true))
        {
            w.Write(c.name); w.Write(c.GetType().Name); Write(w, c.transform.localPosition);
            var q = c.transform.localRotation.Native; w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W);
            Write(w, c.transform.localScale); w.Write(c.contactOffset);
            switch (c)
            {
                case BoxCollider b: Write(w, b.center); Write(w, b.size); break;
                case SphereCollider s: Write(w, s.center); w.Write(s.radius); break;
                case CapsuleCollider p: Write(w, p.center); w.Write(p.radius); w.Write(p.height); w.Write(p.direction); break;
                case MeshCollider m:
                    w.Write(m.convex); foreach (var v in m.sharedMesh.vertices) Write(w, v);
                    foreach (var i in m.sharedMesh.triangles) w.Write(i); break;
            }
        }
        w.Flush(); return Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant();
    }
    private static void Write(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }

    private static Bounds PhysicsBounds(Transform root)
    {
        Bounds? all = null;
        foreach (Collider c in root.Find("Boobees Hitboxes").GetComponentsInChildren<Collider>(true))
        {
            Vector3 Point(Vector3 p) => root.InverseTransformPoint(c.transform.TransformPoint(p));
            var b = new Bounds(Point(Vector3.zero), Vector3.zero);
            switch (c)
            {
                case MeshCollider m:
                    b = new Bounds(Point(m.sharedMesh.vertices[0]), Vector3.zero);
                    foreach (var v in m.sharedMesh.vertices) b.Encapsulate(Point(v)); break;
                case SphereCollider s: b = new Bounds(Point(s.center), Vector3.one * (2*s.radius)); break;
                case CapsuleCollider p:
                    var half = Vector3.zero; half[p.direction] = MathF.Max(0, p.height/2 - p.radius);
                    b = new Bounds(Point(p.center-half), Vector3.zero); b.Encapsulate(Point(p.center+half));
                    b.Expand(2*p.radius); break;
                case BoxCollider box:
                    var halfSize = box.size/2;
                    b = new Bounds(Point(box.center-halfSize), Vector3.zero);
                    for (int i = 1; i < 8; i++) b.Encapsulate(Point(box.center + new Vector3(
                        (i&1)==0 ? -halfSize.x : halfSize.x, (i&2)==0 ? -halfSize.y : halfSize.y,
                        (i&4)==0 ? -halfSize.z : halfSize.z))); break;
            }
            b.Expand(2*c.contactOffset);
            var union = all ?? b; union.Encapsulate(b); all = union;
        }
        return all!.Value;
    }
}
