using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityEngine;
using BoobeesValuables;
static class PillowBreastChecks
{
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static int Main(string[] args)
    {
        try{Run(args);return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static void Run(string[] args)
    {
        var points=new List<(Vector3 p,Vector3 n)>();using(var r=new BinaryReader(File.OpenRead(args[0])))
        {
            Need(new string(r.ReadChars(4))=="BVB1","BVB");r.ReadBytes(12);int parts=r.ReadUInt16();
            for(int j=0;j<parts;j++){r.ReadBytes(r.ReadUInt16());int m=r.ReadUInt16();r.ReadBytes(m*25);int count=r.ReadInt32();
                for(int i=0;i<count;i++){var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());var n=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());r.ReadBytes(8);points.Add((p,n));}
                for(int i=0;i<m;i++)r.ReadBytes(r.ReadInt32()*4);}
        }
        var random=new Random(7251);float minJacobian=float.MaxValue,maxDisplacement=0;
        Vector3 RandomOffset(bool right)=>PillowBreastMotion.Limit(new Vector3((float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1).normalized*.08f,right)*PillowBreastMotion.VisualMultiplier;
        for(int sample=0;sample<150;sample++)
        {
            Vector3 left=RandomOffset(false),right=RandomOffset(true);var seams=new Dictionary<(float,float,float),Vector3>();
            foreach(var vertex in points)
            {
                Vector3 p=vertex.p,n=vertex.n;var shape=SheetSwayShape.Pillow;var a=shape.WeightAt(p-shape.LeftCenter);var b=shape.WeightAt(p-shape.RightCenter);
                minJacobian=Math.Min(minJacobian,PillowBreastMotion.Jacobian(left,right,a,b));
                var axis=Math.Abs(n.y)<.8f?Vector3.up:Vector3.right;var t=(axis-n*Vector3.Dot(axis,n)).normalized;
                PillowBreastMotion.Deform(p,n,new Vector4(t.x,t.y,t.z,1),left,right,a,b,out var moved,out var normal,out var tangent);
                Need(float.IsFinite(moved.x)&&float.IsFinite(normal.y),"Non-finite chest frame");
                Need(Math.Abs(normal.magnitude-1)<.0001,"Normal length");Need(Math.Abs(Vector3.Dot(normal,new Vector3(tangent.x,tangent.y,tangent.z)))<.0001,"Normal/tangent not orthogonal");
                if(p.y>.68f||p.y<.03f||p.z>.06f||Math.Abs(p.x)>.44f)Need(moved.Equals(p),"Face/hem/back/outer wings deformed");
                var key=(p.x,p.y,p.z);if(seams.TryGetValue(key,out var previous))Need(previous.Equals(moved),"Split seam tore");else seams.Add(key,moved);
                maxDisplacement=Math.Max(maxDisplacement,(moved-p).magnitude);
            }
        }
        Need(minJacobian>.12,"Three-axis chest field can fold");Need(maxDisplacement>.06&&maxDisplacement<.16,"Insufficient/excessive breast movement");
        foreach(float dt in new[]{.01f,.02f,1f/30})
        {
            Vector3 left=Vector3.zero,speed=Vector3.zero;float peak=0,previousVelocity=0;
            for(int i=0;i<(int)(3/dt);i++)
            {
                float time=i*dt,currentVelocity=.08f*8f*MathF.Cos(time*8);
                PillowBreastMotion.Advance(ref left,ref speed,new Vector3(0,0,currentVelocity-previousVelocity),new Vector3(0,-9.81f,0),true,false,dt);previousVelocity=currentVelocity;peak=Math.Max(peak,Math.Abs(left.z));
            }
            Need(peak>.025,"Ordinary motion does not excite three-axis chest spring");
            for(int i=0;i<(int)(5/dt);i++)PillowBreastMotion.Advance(ref left,ref speed,Vector3.zero,Vector3.zero,false,false,dt);
            Need(left.Equals(Vector3.zero)&&speed.Equals(Vector3.zero),"Released chest never settles exactly");
        }
        string json=JsonSerializer.Serialize(new{success=true,vertices=points.Count,randomExtremePairs=150,minJacobian,maxDisplacement,threeAxisMovement=true,ordinaryMotionResponse=true,protectedRegionsFixed=true,splitSeamsPreserved=true,releasedRestExact=true,scope="Actual shared C# chest solver/deformation and runtime mesh with arithmetic fixture"},new JsonSerializerOptions{WriteIndented=true});File.WriteAllText(args[1],json);Console.WriteLine(json);
    }
}
