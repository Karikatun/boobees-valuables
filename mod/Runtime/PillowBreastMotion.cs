using UnityEngine;

namespace BoobeesValuables
{
    internal static class PillowBreastMotion
    {
        internal const float MaxOffset=.08f,VisualMultiplier=1.25f;

        internal static Vector3 Limit(Vector3 value,bool right)
        {
            value=Vector3.ClampMagnitude(value,MaxOffset);
            value.x=right?Mathf.Max(-.025f,value.x):Mathf.Min(.025f,value.x);
            return value;
        }

        internal static void Advance(ref Vector3 displacement,ref Vector3 velocity,Vector3 velocityChange,
            Vector3 localGravity,bool held,bool right,float dt)
        {
            // A velocity change excites a real three-axis spring instead of a vertical-only pose.
            velocity-=Vector3.ClampMagnitude(velocityChange,2.5f)*.65f;
            velocity=Vector3.ClampMagnitude(velocity,1.5f);
            Vector3 rest=held?localGravity.normalized*.012f:Vector3.zero;
            velocity+=((rest-displacement)*110f-velocity*8f)*dt;
            displacement=Vector3.ClampMagnitude(displacement+velocity*dt,MaxOffset);
            // Prevent the two cloth lobes from collapsing through the centre seam.
            if(right && displacement.x<-.025f){displacement.x=-.025f;if(velocity.x<0)velocity.x=0;}
            if(!right && displacement.x>.025f){displacement.x=.025f;if(velocity.x>0)velocity.x=0;}
            if(!held && displacement.sqrMagnitude<1e-8f && velocity.sqrMagnitude<4e-6f)
                displacement=velocity=Vector3.zero;
        }

        internal static float Jacobian(Vector3 left,Vector3 right,Vector4 a,Vector4 b)
        {
            Vector3 x=Vector3.right+left*a.x+right*b.x;
            Vector3 y=Vector3.up+left*a.y+right*b.y;
            Vector3 z=Vector3.forward+left*a.z+right*b.z;
            return Vector3.Dot(x,Vector3.Cross(y,z));
        }

        internal static void Deform(Vector3 restPoint,Vector3 restNormal,Vector4 restTangent,
            Vector3 left,Vector3 right,Vector4 a,Vector4 b,out Vector3 point,out Vector3 normal,out Vector4 tangent)
        {
            if((a.w==0&&b.w==0)||(left==Vector3.zero&&right==Vector3.zero))
            {point=restPoint;normal=restNormal;tangent=restTangent;return;}
            point=restPoint+left*a.w+right*b.w;
            Vector3 x=Vector3.right+left*a.x+right*b.x;
            Vector3 y=Vector3.up+left*a.y+right*b.y;
            Vector3 z=Vector3.forward+left*a.z+right*b.z;
            normal=(Vector3.Cross(y,z)*restNormal.x+Vector3.Cross(z,x)*restNormal.y+Vector3.Cross(x,y)*restNormal.z).normalized;
            var t=(x*restTangent.x+y*restTangent.y+z*restTangent.z).normalized;
            tangent=new Vector4(t.x,t.y,t.z,restTangent.w);
        }
    }
}
