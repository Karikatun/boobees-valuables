using UnityEngine;

namespace BoobeesValuables
{
    // A supported soft beam in mesh coordinates. The cross section follows its tangent.
    internal readonly struct PillowBendShape
    {
        internal const float MaximumBend=.40f;
        private const float RadiusSquared=.75f*.75f;
        private readonly Vector3 direction,side;
        private readonly float amplitude,horizontalAmplitude,verticalBend,firstSupport,secondSupport;
        private readonly bool twoSupports;
        internal bool Flat=>amplitude<.00001f;

        internal PillowBendShape(Vector2 bend,float first,float second,bool two)
            :this(new Vector3(bend.x,0,bend.y),first,second,two){}

        internal PillowBendShape(Vector3 bend,float first,float second,bool two)
        {
            amplitude=bend.magnitude;
            horizontalAmplitude=Mathf.Sqrt(bend.x*bend.x+bend.z*bend.z);verticalBend=bend.y;
            direction=horizontalAmplitude>.00001f?new Vector3(bend.x/horizontalAmplitude,0,bend.z/horizontalAmplitude):Vector3.right;
            side=new Vector3(direction.z,0,-direction.x);
            firstSupport=first;secondSupport=second;twoSupports=two;
        }

        private static void Support(float d,out float value,out float first,out float second)
        {
            float q=d*d+RadiusSquared,inv=1f/q;
            value=d*d*inv;
            first=2*d*RadiusSquared*inv*inv;
            second=2*RadiusSquared*(RadiusSquared-3*d*d)*inv*inv*inv;
        }

        private void Frame(float y,out Vector3 center,out Vector3 across,out Vector3 tangent,out float curvature,out float length)
        {
            Support(y-firstSupport,out float w,out float dw,out float ddw);
            if(twoSupports)
            {
                Support(y-secondSupport,out float b,out float db,out float ddb);
                ddw=ddw*b+2*dw*db+w*ddb;dw=dw*b+w*db;w*=b;
            }
            float slope=horizontalAmplitude*dw,axial=1+verticalBend*dw;
            length=Mathf.Sqrt(axial*axial+slope*slope);float inv=1/length;
            center=Vector3.up*(y+verticalBend*w)+direction*(horizontalAmplitude*w);
            across=(direction*axial-Vector3.up*slope)*inv;
            tangent=(Vector3.up*axial+direction*slope)*inv;
            curvature=horizontalAmplitude*ddw*inv*inv*inv;
        }

        internal Vector3 MapPoint(Vector3 point)
        {
            if(Flat)return point;
            Frame(point.y,out Vector3 center,out Vector3 across,out _,out _,out _);
            return center+across*Vector3.Dot(point,direction)+side*Vector3.Dot(point,side);
        }

        internal Quaternion RotationAt(float y)
        {
            if(Flat)return Quaternion.identity;
            Frame(y,out _,out _,out Vector3 tangent,out _,out _);
            return Quaternion.FromToRotation(Vector3.up,tangent);
        }

        internal float Jacobian(Vector3 point)
        {
            if(Flat)return 1;
            Frame(point.y,out _,out _,out _,out float curvature,out float length);
            return length*(1-Vector3.Dot(point,direction)*curvature);
        }

        internal void Deform(Vector3 point,Vector3 normal,Vector4 tangent,out Vector3 moved,out Vector3 movedNormal,out Vector4 movedTangent)
        {
            if(Flat){moved=point;movedNormal=normal;movedTangent=tangent;return;}
            Frame(point.y,out Vector3 center,out Vector3 across,out Vector3 along,out float curvature,out float length);
            float radial=Vector3.Dot(point,direction),stretch=length*(1-radial*curvature);
            moved=center+across*radial+side*Vector3.Dot(point,side);
            movedNormal=(across*Vector3.Dot(normal,direction)+side*Vector3.Dot(normal,side)+along*(normal.y/stretch)).normalized;
            var t=new Vector3(tangent.x,tangent.y,tangent.z);
            Vector3 transformed=(across*Vector3.Dot(t,direction)+side*Vector3.Dot(t,side)+along*(t.y*stretch)).normalized;
            movedTangent=new Vector4(transformed.x,transformed.y,transformed.z,tangent.w);
        }

        internal static void Advance(ref Vector2 bend,ref Vector2 velocity,Vector2 target,float dt)
        {
            target=Vector2.ClampMagnitude(target,MaximumBend);
            velocity+=(80f*(target-bend)-12f*velocity)*dt;
            bend=Vector2.ClampMagnitude(bend+velocity*dt,MaximumBend);
            if(target==Vector2.zero && bend.sqrMagnitude<1e-8f && velocity.sqrMagnitude<1e-6f)
                bend=velocity=Vector2.zero;
        }

        internal static void Advance(ref Vector3 bend,ref Vector3 velocity,Vector3 target,float dt)
        {
            target=Vector3.ClampMagnitude(target,MaximumBend);
            velocity+=(80f*(target-bend)-12f*velocity)*dt;
            bend=Vector3.ClampMagnitude(bend+velocity*dt,MaximumBend);
            if(target.sqrMagnitude==0 && bend.sqrMagnitude<1e-8f && velocity.sqrMagnitude<1e-6f)
                bend=velocity=Vector3.zero;
        }
    }
}
