// Value-type arithmetic only: this does not emulate Unity callbacks, meshes or PhysX.
using System;
namespace UnityEngine
{
    public struct Vector2 : IEquatable<Vector2>
    {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 zero=>new();
        public float sqrMagnitude=>x*x+y*y;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public static Vector2 ClampMagnitude(Vector2 p,float limit)=>p.magnitude>limit?p*(limit/p.magnitude):p;
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float b)=>new(a.x*b,a.y*b);
        public static Vector2 operator *(float b,Vector2 a)=>a*b;
        public bool Equals(Vector2 p)=>x==p.x&&y==p.y;
        public override bool Equals(object? p)=>p is Vector2 v&&Equals(v);
        public override int GetHashCode()=>HashCode.Combine(x,y);
        public static bool operator ==(Vector2 a,Vector2 b)=>a.Equals(b);
        public static bool operator !=(Vector2 a,Vector2 b)=>!a.Equals(b);
    }
    public struct Quaternion
    {
        public static Quaternion identity=>new();
        public static Quaternion FromToRotation(Vector3 a,Vector3 b)=>throw new NotSupportedException("Quaternion/collider poses are checked in the native game probe.");
    }
    public struct Vector3 : IEquatable<Vector3>
    {
        public float x,y,z;
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static Vector3 up=>new(0,1,0);
        public static Vector3 right=>new(1,0,0);
        public static Vector3 zero=>new();
        public static Vector3 forward=>new(0,0,1);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 ClampMagnitude(Vector3 p,float limit)=>p.magnitude>limit?p*(limit/p.magnitude):p;
        public float magnitude=>MathF.Sqrt(x*x+y*y+z*z);
        public Vector3 normalized=>magnitude>1e-10f?this/magnitude:new Vector3();
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 Scale(Vector3 a,Vector3 b)=>new(a.x*b.x,a.y*b.y,a.z*b.z);
        public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator *(float b,Vector3 a)=>a*b;
        public static Vector3 operator /(Vector3 a,float b)=>a*(1/b);
        public bool Equals(Vector3 p)=>x==p.x&&y==p.y&&z==p.z;
        public override bool Equals(object? p)=>p is Vector3 v&&Equals(v);
        public override int GetHashCode()=>HashCode.Combine(x,y,z);
        public static bool operator ==(Vector3 a,Vector3 b)=>a.Equals(b);
        public static bool operator !=(Vector3 a,Vector3 b)=>!a.Equals(b);
    }
    public struct Vector4
    {
        public float x,y,z,w;
        public Vector4(float a,float b,float c,float d){x=a;y=b;z=c;w=d;}
        public static Vector4 zero=>new();
        public static Vector4 operator +(Vector4 a,Vector4 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z,a.w+b.w);
        public static Vector4 operator *(float b,Vector4 a)=>new(a.x*b,a.y*b,a.z*b,a.w*b);
    }
    public static class Mathf
    {
        public static float Clamp(float v,float min,float max)=>Math.Clamp(v,min,max);
        public static float Abs(float v)=>MathF.Abs(v);
        public static float Sqrt(float v)=>MathF.Sqrt(v);
        public static float Max(float a,float b)=>MathF.Max(a,b);
        public static float Min(float a,float b)=>MathF.Min(a,b);
    }
}
