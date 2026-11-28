using System.Collections.Generic;
using UnityEngine;

namespace BoobeesValuables
{
    // The liquid is a visual mesh. Only the authored cup walls participate in physics.
    public sealed class BooLiquidVolume : MonoBehaviour
    {
        public float Radius;
        public float Height;
        public float Remaining = 1;
        private Mesh mesh = null!;
        private Vector3 previousUp = Vector3.zero;
        private float previousRemaining = -1;
        private float nextRefresh;
        private readonly List<Vector3> vertices = new List<Vector3>(256);
        private readonly List<int> triangles = new List<int>(384);
        private readonly List<Vector3> rim = new List<Vector3>(64);
        private readonly List<Vector3> polygon = new List<Vector3>(32);

        private void Awake()
        {
            mesh = new Mesh { name = "Boobees clipped honey" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        internal float Capacity()
        {
            Vector3 up = LocalUp();
            return CupMath.MaximumRetained(up.x, up.y, up.z, Radius, Height);
        }

        private void LateUpdate()
        {
            if (Time.time < nextRefresh) return;
            nextRefresh = Time.time + .05f;
            Vector3 up = LocalUp();
            if (Mathf.Abs(Remaining - previousRemaining) < .0001f && (up - previousUp).sqrMagnitude < .00001f) return;
            if (previousRemaining > Remaining) EmitDrops(up,previousRemaining-Remaining);
            previousUp = up; previousRemaining = Remaining;
            vertices.Clear(); triangles.Clear(); rim.Clear();
            if (Remaining > .001f)
            {
                float plane = CupMath.SurfacePlane(up.x, up.y, up.z, Radius, Height, Remaining);
                const int segments = 32;
                for (int i = 0; i < segments; i++)
                {
                    float a = i * Mathf.PI * 2 / segments, b = (i + 1) * Mathf.PI * 2 / segments;
                    Vector3 lowA = new Vector3(Mathf.Cos(a) * Radius, 0, Mathf.Sin(a) * Radius);
                    Vector3 lowB = new Vector3(Mathf.Cos(b) * Radius, 0, Mathf.Sin(b) * Radius);
                    Vector3 highA = lowA + Vector3.up * Height, highB = lowB + Vector3.up * Height;
                    ClipFace(new[] { lowA, highA, highB, lowB }, up, plane);
                }
                var bottom = new Vector3[segments];
                var top = new Vector3[segments];
                for (int i = 0; i < segments; i++)
                {
                    float a = i * Mathf.PI * 2 / segments;
                    bottom[i] = new Vector3(Mathf.Cos(a) * Radius, 0, Mathf.Sin(a) * Radius);
                    top[segments - 1 - i] = bottom[i] + Vector3.up * Height;
                }
                ClipFace(bottom, up, plane); ClipFace(top, up, plane);
                if (rim.Count >= 3)
                {
                    Vector3 center = Vector3.zero;
                    foreach (Vector3 point in rim) center += point;
                    center /= rim.Count;
                    Vector3 x = Vector3.Cross(up, Mathf.Abs(up.y) < .9f ? Vector3.up : Vector3.right).normalized;
                    Vector3 z = Vector3.Cross(up, x);
                    rim.Sort((a, b) => Mathf.Atan2(Vector3.Dot(a-center,z),Vector3.Dot(a-center,x))
                        .CompareTo(Mathf.Atan2(Vector3.Dot(b-center,z),Vector3.Dot(b-center,x))));
                    AddFace(rim);
                }
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        private void ClipFace(IReadOnlyList<Vector3> source, Vector3 up, float plane)
        {
            polygon.Clear();
            for (int i = 0; i < source.Count; i++)
            {
                Vector3 a = source[i], b = source[(i+1)%source.Count];
                float da = Vector3.Dot(up, a) - plane, db = Vector3.Dot(up, b) - plane;
                if (da <= 0) polygon.Add(a);
                if ((da <= 0) == (db <= 0)) continue;
                Vector3 intersection = Vector3.LerpUnclamped(a,b,da/(da-db));
                polygon.Add(intersection);
                bool duplicate = false;
                foreach (Vector3 point in rim) if ((point-intersection).sqrMagnitude < .00000001f) { duplicate=true; break; }
                if (!duplicate) rim.Add(intersection);
            }
            AddFace(polygon);
        }

        private Vector3 LocalUp() => transform.localToWorldMatrix.transpose.MultiplyVector(Vector3.up).normalized;

        private void AddFace(IReadOnlyList<Vector3> face)
        {
            int start = vertices.Count;
            for (int i = 0; i < face.Count; i++) vertices.Add(face[i]);
            for (int i = 1; i < face.Count - 1; i++) { triangles.Add(start); triangles.Add(start+i); triangles.Add(start+i+1); }
        }

        private void EmitDrops(Vector3 up,float loss)
        {
            float radial = Mathf.Sqrt(up.x*up.x+up.z*up.z);
            if (radial < .02f || BooHoneyDrop.Active >= 96) return;
            Vector3 outward = new Vector3(-up.x/radial,0,-up.z/radial);
            Vector3 point = transform.TransformPoint(outward*(Radius+.012f)+Vector3.up*Height);
            var material = GetComponent<MeshRenderer>().sharedMaterial;
            int count = Mathf.Clamp(Mathf.CeilToInt(loss*40),1,4);
            for(int i=0;i<count && BooHoneyDrop.Active<96;i++)
                BooHoneyDrop.Create(point,transform.TransformDirection(outward)*.25f+Vector3.down*.12f,material);
        }

        private void OnDestroy() { if (mesh) Destroy(mesh); }
    }

    public sealed class BooHoneyDrop : MonoBehaviour
    {
        internal static int Active { get; private set; }
        private static Mesh? geometry;
        private Vector3 velocity;
        private float expires;
        internal static void Create(Vector3 point,Vector3 speed,Material material)
        {
            if (!geometry)
            {
                geometry=new Mesh {name="Boobees honey droplet",vertices=new[]{Vector3.up,Vector3.down,Vector3.right,Vector3.left,Vector3.forward,Vector3.back},
                    triangles=new[]{0,4,2,0,3,4,0,5,3,0,2,5,1,2,4,1,4,3,1,3,5,1,5,2}};
                geometry.RecalculateNormals(); geometry.RecalculateBounds();
            }
            var obj=new GameObject("Boobees cosmetic honey drop");obj.transform.position=point;obj.transform.localScale=Vector3.one*.014f;
            obj.AddComponent<MeshFilter>().sharedMesh=geometry;obj.AddComponent<MeshRenderer>().sharedMaterial=material;
            var drop=obj.AddComponent<BooHoneyDrop>();drop.velocity=speed;drop.expires=Time.time+.55f;Active++;
        }
        private void Update()
        {
            velocity+=Vector3.down*(9.81f*Time.deltaTime);transform.position+=velocity*Time.deltaTime;
            if(Time.time>=expires)Destroy(gameObject);
        }
        private void OnDestroy() { Active=Mathf.Max(0,Active-1); }
    }
}
