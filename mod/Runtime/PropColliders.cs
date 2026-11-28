using System;
using UnityEngine;

namespace BoobeesValuables
{
    internal sealed class PropColliders
    {
        private readonly Transform root;
        private readonly int layer;
        private int count;

        private PropColliders(Transform parent, int layer)
        {
            root = new GameObject("Boobees Hitboxes") { layer = layer }.transform;
            root.SetParent(parent, false);
            this.layer = layer;
        }

        internal static int Attach(string asset, Transform parent, int layer)
        {
            var hitboxes = new PropColliders(parent, layer);
            switch (asset)
            {
                case "01-honey-tin": hitboxes.Tin(); break;
                case "03-hive-radio": hitboxes.Radio(); break;
                case "04-honeycomb-lantern": hitboxes.Lantern(); break;
                case "05-boo-globe": hitboxes.Globe(); break;
                case "06-cast-iron-boobee": hitboxes.Statue(); break;
                default: throw new ArgumentOutOfRangeException(nameof(asset));
            }
            return hitboxes.count;
        }

        internal static Vector3 LocalMassCenter(string asset, Vector3 authoredCenter = default) => asset switch
        {
            "03-hive-radio" => V(0f, -.21f, .003f),
            "04-honeycomb-lantern" => Vector3.down * .155f,
            "06-cast-iron-boobee" => Vector3.down * .82f,
            "12-boo-box" => V(0f, -.22f, .065f),
            "13-boo-camera" => V(0f, -.22f, -.012f),
            "15-boo-bidons" => V(0f, -.79f, 0f),
            _ => authoredCenter
        };

        private void Tin()
        {
            Hull("Round enamel body", 12, new Ring(-.141f, .141f, .138f, .006f),
                new Ring(.026f, .14f, .138f, .006f));
            Hull("Lid rim", 12, new Ring(.024f, .143f, .140f, .006f),
                new Ring(.057f, .132f, .132f, .006f));
            Box("Latch", V(0,-.015f,-.138f), V(.036f,.070f,.020f));
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Ball("Handle hinge", V(sign * .145f,.007f,.007f),.013f);
                Bar("Handle upright", V(sign * .146f,.015f,.007f), V(sign * .128f,.085f,.006f), .009f);
                Bar("Handle shoulder", V(sign * .128f,.085f,.006f), V(sign * .091f,.132f,.006f), .009f);
            }
            Bar("Handle top", V(-.091f,.132f,.006f), V(.091f,.132f,.006f), .009f);
        }

        private void Radio()
        {
            Hull("Beveled cabinet", 8, true, new Ring(-.193f,.178f,.079f,.004f),
                new Ring(-.174f,.196f,.094f,.004f), new Ring(.054f,.196f,.094f,.004f),
                new Ring(.076f,.173f,.081f,.006f));
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Cabinet foot", V(side*.15f,-.210f,-.061f), V(.049f,.035f,.039f));
                Box("Cabinet foot", V(side*.15f,-.210f,.067f), V(.049f,.035f,.039f));
                Bar("Handle leg", V(side*.102f,.065f,.013f), V(side*.073f,.112f,.013f), .010f);
            }
            Bar("Handle top", V(-.073f,.112f,.013f), V(.073f,.112f,.013f), .010f);
            Box("Speaker surround", V(-.055f,-.055f,-.093f), V(.176f,.163f,.014f));
            Ball("Tuning knob", V(.116f,-.044f,-.089f), .019f);
            Ball("Tuning knob", V(.116f,-.101f,-.089f), .019f);
            Bar("Antenna", V(.108f,.068f,.039f), V(.194f,.221f,.095f), .006f);
        }

        private void Lantern()
        {
            Hull("Hexagonal base", 6, new Ring(-.172f,.114f,.115f,0),
                new Ring(-.140f,.104f,.104f,0));
            Hull("Tapered honeycomb panes", 6, new Ring(-.142f,.101f,.101f,0),
                new Ring(.042f,.066f,.068f,0));
            Hull("Hexagonal crown", 6, new Ring(.041f,.081f,.081f,0),
                new Ring(.061f,.080f,.079f,0), new Ring(.105f,.031f,.031f,0));
            Box("Loop mount", V(0,.108f,0), V(.044f,.018f,.023f));
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                float b = (i + 1) * Mathf.PI / 3f;
                Bar("Loop segment", V(.025f * Mathf.Cos(a),.143f + .026f * Mathf.Sin(a),0),
                    V(.025f * Mathf.Cos(b),.143f + .026f * Mathf.Sin(b),0), .005f);
            }
        }

        private void Globe()
        {
            Hull("Scalloped pedestal", 12, new Ring(-.154f,.116f,.115f,0),
                new Ring(-.137f,.115f,.115f,0), new Ring(-.103f,.106f,.108f,0),
                new Ring(-.068f,.094f,.095f,0));
            Ball("Glass globe", V(0,.0295f,0), .1245f);
            Box("Gold medallion", V(0,-.107f,-.104f), V(.057f,.045f,.015f));
        }

        private void Statue()
        {
            Hull("Beveled cast-iron plinth", 8, true,
                new Ring(-.862f,.644f,.552f,-.015f), new Ring(-.816f,.665f,.577f,-.015f),
                new Ring(-.694f,.661f,.562f,-.015f), new Ring(-.609f,.594f,.515f,-.005f));
            Hull("Flared drapery", 12, new Ring(-.609f,.668f,.557f,.004f),
                new Ring(-.509f,.682f,.548f,.012f), new Ring(-.118f,.423f,.374f,.016f));
            Hull("Torso", 10, new Ring(-.203f,.442f,.372f,.015f),
                new Ring(.195f,.331f,.326f,.015f), new Ring(.461f,.258f,.228f,.017f));
            Bar("Rounded hood", V(0,.359f,-.013f), V(0,.501f,-.007f), .205f);
            for (int sign=-1; sign<=1; sign+=2)
            {
                Ball("Front drapery", V(sign*.180f,.129f,-.300f), .182f);
                Bar("Large wing", V(sign*.369f,.301f,.255f), V(sign*.466f,.498f,.328f), .091f);
                Bar("Small wing", V(sign*.355f,.258f,.266f), V(sign*.471f,.218f,.310f), .075f);
                Bar("Antenna stalk", V(sign*.133f,.592f,-.067f), V(sign*.212f,.773f,-.061f), .040f);
                Ball("Antenna tip", V(sign*.219f,.788f,-.065f), .070f);
            }
        }

        private Transform NewCollider(string name, Vector3 point)
        {
            var child = new GameObject(name) { layer = layer, tag = "Phys Grab Object" };
            child.transform.SetParent(root, false);
            child.transform.localPosition = point;
            child.AddComponent<PhysGrabObjectCollider>().colliderID = count++;
            return child.transform;
        }

        private void Box(string name, Vector3 point, Vector3 size)
        {
            NewCollider(name, point).gameObject.AddComponent<BoxCollider>().size = size;
        }

        private void Ball(string name, Vector3 point, float radius)
        {
            NewCollider(name, point).gameObject.AddComponent<SphereCollider>().radius = radius;
        }

        private void Bar(string name, Vector3 from, Vector3 to, float radius)
        {
            Transform child = NewCollider(name, (from + to) / 2f);
            child.localRotation = Quaternion.FromToRotation(Vector3.up, to - from);
            var capsule = child.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = (to - from).magnitude + 2f * radius;
        }

        private readonly struct Ring
        {
            internal readonly float Y, XRadius, ZRadius, ZCenter;
            internal Ring(float y, float xRadius, float zRadius, float zCenter)
            {
                Y=y; XRadius=xRadius; ZRadius=zRadius; ZCenter=zCenter;
            }
        }

        private void Hull(string name, int sides, params Ring[] rings) => Hull(name,sides,false,rings);

        private void Hull(string name, int sides, bool chamfered, params Ring[] rings)
        {
            var vertices = new Vector3[rings.Length * sides];
            var triangles = new System.Collections.Generic.List<int>();
            Vector2[] bevel =
            {
                new Vector2(1,.72f), new Vector2(.78f,1), new Vector2(-.78f,1), new Vector2(-1,.72f),
                new Vector2(-1,-.72f), new Vector2(-.78f,-1), new Vector2(.78f,-1), new Vector2(1,-.72f)
            };
            for (int r=0;r<rings.Length;r++)
            {
                Ring shape=rings[r];
                for (int side=0;side<sides;side++)
                {
                    float angle=side*2f*Mathf.PI/sides;
                    Vector2 direction=chamfered?bevel[side]:new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    vertices[r*sides+side] = V(shape.XRadius*direction.x,shape.Y,shape.ZCenter+shape.ZRadius*direction.y);
                    if (r == 0) continue;
                    int a = (r - 1) * sides + side;
                    int b = (r - 1) * sides + (side + 1) % sides;
                    triangles.Add(a); triangles.Add(a+sides); triangles.Add(b);
                    triangles.Add(b); triangles.Add(a+sides); triangles.Add(b+sides);
                }
            }
            for (int side=1;side<sides-1;side++)
            {
                triangles.Add(0); triangles.Add(side); triangles.Add(side+1);
                int top=(rings.Length-1)*sides;
                triangles.Add(top); triangles.Add(top+side+1); triangles.Add(top+side);
            }

            var geometry = new Mesh { name = "Boobees collision | "+name, vertices = vertices, triangles = triangles.ToArray() };
            geometry.RecalculateBounds();
            var collider = NewCollider(name, Vector3.zero).gameObject.AddComponent<MeshCollider>();
            collider.convex = true;
            collider.sharedMesh = geometry;
        }

        private static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);
    }
}
