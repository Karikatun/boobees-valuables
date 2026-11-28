// Managed scene/math fixture for the actual collider authoring and placement code.
// This does not emulate PhysX, Unity activation, callbacks, or gameplay.
using System;
using System.Collections.Generic;
using System.Linq;
using N = System.Numerics;

public sealed class ValuableVolume
{
    public enum Type { Tiny, Small, Medium, Big, Wide, Tall, VeryTall }
}
public sealed class PhysGrabObjectCollider : UnityEngine.Component
{
    public int colliderID;
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => default;
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float this[int i]
        {
            get => i switch { 0 => x, 1 => y, 2 => z, _ => throw new IndexOutOfRangeException() };
            set { switch (i) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; default: throw new IndexOutOfRangeException(); } }
        }
        public static Vector3 zero => new(0, 0, 0);
        public static Vector3 one => new(1, 1, 1);
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 down => new(0, -1, 0);
        public static Vector3 back => new(0, 0, -1);
        public float magnitude => MathF.Sqrt(x*x + y*y + z*z);
        internal N.Vector3 Native => new(x, y, z);
        internal static Vector3 From(N.Vector3 v) => new(v.X, v.Y, v.Z);
        public static Vector3 operator +(Vector3 a, Vector3 b) => From(a.Native + b.Native);
        public static Vector3 operator -(Vector3 a, Vector3 b) => From(a.Native - b.Native);
        public static Vector3 operator *(Vector3 a, float b) => From(a.Native * b);
        public static Vector3 operator /(Vector3 a, float b) => From(a.Native / b);
    }
    public struct Quaternion
    {
        internal N.Quaternion Native;
        public static Quaternion identity => new() { Native = N.Quaternion.Identity };
        public static Quaternion FromToRotation(Vector3 from, Vector3 to)
        {
            var a = N.Vector3.Normalize(from.Native);
            var b = N.Vector3.Normalize(to.Native);
            float dot = Math.Clamp(N.Vector3.Dot(a, b), -1, 1);
            if (dot > .999999f) return identity;
            var axis = N.Vector3.Cross(a, b);
            if (axis.LengthSquared() < .000001f) axis = N.Vector3.UnitX;
            return new Quaternion { Native = N.Quaternion.CreateFromAxisAngle(N.Vector3.Normalize(axis), MathF.Acos(dot)) };
        }
    }
    public static class Mathf
    {
        public const float PI = MathF.PI;
        public static float Cos(float x) => MathF.Cos(x);
        public static float Sin(float x) => MathF.Sin(x);
        public static float Max(float a, float b) => MathF.Max(a, b);
    }
    public struct Bounds
    {
        public Vector3 center, size;
        public Bounds(Vector3 center, Vector3 size) { this.center = center; this.size = size; }
        public Vector3 min => center - size / 2;
        public Vector3 max => center + size / 2;
        public void Expand(float amount) => size += Vector3.one * amount;
        public void Encapsulate(Vector3 point)
        {
            Vector3 low = Vector3.From(N.Vector3.Min(min.Native, point.Native));
            Vector3 high = Vector3.From(N.Vector3.Max(max.Native, point.Native));
            center = (low + high) / 2; size = high - low;
        }
        public void Encapsulate(Bounds other) { Encapsulate(other.min); Encapsulate(other.max); }
    }
    public class Component
    {
        public GameObject gameObject = null!;
        public Transform transform => gameObject.transform;
        public string name => gameObject.name;
    }
    public sealed class Transform : Component
    {
        public Transform? parent;
        public readonly List<Transform> children = new();
        public Vector3 localPosition;
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 localScale = Vector3.one;
        public void SetParent(Transform other, bool worldPositionStays)
        {
            if (worldPositionStays) throw new NotSupportedException();
            parent?.children.Remove(this); parent = other; other.children.Add(this);
        }
        public Transform Find(string name) => children.Single(t => t.name == name);
        public Vector3 TransformPoint(Vector3 local)
        {
            var scaled = new N.Vector3(local.x * localScale.x, local.y * localScale.y, local.z * localScale.z);
            var point = Vector3.From(N.Vector3.Transform(scaled, localRotation.Native)) + localPosition;
            return parent == null ? point : parent.TransformPoint(point);
        }
        public Vector3 InverseTransformPoint(Vector3 world)
        {
            var point = (parent == null ? world : parent.InverseTransformPoint(world)) - localPosition;
            var rotated = N.Vector3.Transform(point.Native, N.Quaternion.Inverse(localRotation.Native));
            return new Vector3(rotated.X/localScale.x, rotated.Y/localScale.y, rotated.Z/localScale.z);
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component =>
            gameObject.components.OfType<T>().Concat(children.SelectMany(c => c.GetComponentsInChildren<T>(includeInactive))).ToArray();
    }
    public sealed class GameObject
    {
        public string name, tag = "";
        public int layer;
        public readonly Transform transform;
        internal readonly List<Component> components = new();
        public GameObject(string name)
        {
            this.name = name; transform = new Transform { gameObject = this }; components.Add(transform);
        }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this }; components.Add(component); return component;
        }
    }
    public class Collider : Component { public float contactOffset = .01f; }
    public sealed class BoxCollider : Collider { public Vector3 center, size = Vector3.one; }
    public sealed class SphereCollider : Collider { public Vector3 center; public float radius = .5f; }
    public sealed class CapsuleCollider : Collider
    {
        public Vector3 center;
        public float radius = .5f, height = 2f;
        public int direction = 1;
    }
    public sealed class MeshCollider : Collider { public bool convex; public Mesh sharedMesh = null!; }
    public sealed class Mesh
    {
        public string name = "";
        public Vector3[] vertices = Array.Empty<Vector3>();
        public Vector3[] normals = Array.Empty<Vector3>();
        public Vector2[] uv = Array.Empty<Vector2>();
        public int[] triangles = Array.Empty<int>();
        public Bounds bounds;
        public void RecalculateBounds()
        {
            bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (Vector3 point in vertices) bounds.Encapsulate(point);
        }
    }
}
