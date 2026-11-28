using UnityEngine;

namespace BoobeesValuables
{
    // Mesh-local fields; no physics or collider state is modified by this deformation.
    internal readonly struct SheetSwayShape
    {
        internal static readonly SheetSwayShape Statue = new SheetSwayShape(
            new Vector3(-.175f,.15f,-.43f), new Vector3(.175f,.15f,-.43f), new Vector3(16f,10.4f,18.9f));
        internal static readonly SheetSwayShape Pillow = new SheetSwayShape(
            new Vector3(-.145f,.355f,-.195f), new Vector3(.145f,.355f,-.195f),
            new Vector3(1f/(.28f*.28f),1f/(.30f*.30f),1f/(.25f*.25f)));
        internal const float MaxOffset=.060f, VisualMultiplier=1.35f;
        internal readonly Vector3 LeftCenter,RightCenter;
        private readonly Vector3 inverseRadiiSquared;

        private SheetSwayShape(Vector3 left,Vector3 right,Vector3 inverseRadii)
        { LeftCenter=left;RightCenter=right;inverseRadiiSquared=inverseRadii; }

        internal Vector4 WeightAt(Vector3 distance)
        {
            Vector3 scaled=Vector3.Scale(distance,inverseRadiiSquared);
            float strength=1f-Vector3.Dot(distance,scaled);
            if(strength<=0f)return Vector4.zero;
            Vector3 gradient=-4f*strength*scaled;
            return new Vector4(gradient.x,gradient.y,gradient.z,strength*strength);
        }

        internal static void Advance(ref float displacement,ref float velocity,float step)
        {
            velocity=Mathf.Clamp(velocity,-2f,2f);
            velocity-=(250f*displacement+15f*velocity)*step;
            displacement=Mathf.Clamp(displacement+velocity*step,-MaxOffset,MaxOffset);
            if(Mathf.Abs(displacement)<.00018f && Mathf.Abs(velocity)<.003f)
                displacement=velocity=0f;
        }

        internal static void Deform(Vector3 restPoint,Vector3 restNormal,Vector4 restTangent,Vector4 field,
            out Vector3 point,out Vector3 normal,out Vector4 tangent)
        {
            point=restPoint+Vector3.up*field.w;normal=restNormal;tangent=restTangent;
            if(field.Equals(Vector4.zero))return;
            // Transform the tangent frame through the same smooth vertical displacement field.
            float ny=normal.y/(1f+field.y);
            normal=new Vector3(normal.x-field.x*ny,ny,normal.z-field.z*ny).normalized;
            var direction=new Vector3(tangent.x,
                tangent.y+field.x*tangent.x+field.y*tangent.y+field.z*tangent.z,tangent.z).normalized;
            tangent=new Vector4(direction.x,direction.y,direction.z,tangent.w);
        }
    }
}
