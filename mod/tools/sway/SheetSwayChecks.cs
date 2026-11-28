using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BoobeesValuables;
using UnityEngine;

internal static class SheetSwayChecks
{
    record Vertex(Vector3 Position,Vector3 Normal);
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static float[] V(Vector3 p)=>new[]{p.x,p.y,p.z};
    static List<Vertex> Read(string path, out float height)
    {
        using var r=new BinaryReader(File.OpenRead(path));Need(new string(r.ReadChars(4))=="BVB1","BVB header");
        r.ReadSingle();height=r.ReadSingle();r.ReadSingle();
        Need(float.IsFinite(height)&&height>0,"Invalid BVB height");
        int count=r.ReadUInt16();var result=new List<Vertex>();
        for(int i=0;i<count;i++)
        {
            r.ReadBytes(r.ReadUInt16());int materials=r.ReadUInt16();r.ReadBytes(materials*25);int vertices=r.ReadInt32();
            for(int j=0;j<vertices;j++)
            {
                var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                var n=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());r.ReadBytes(8);result.Add(new(p,n));
            }
            for(int j=0;j<materials;j++)r.ReadBytes(r.ReadInt32()*4);
        }
        Need(r.BaseStream.Position==r.BaseStream.Length,"Unexpected mesh data");return result;
    }
    static Vector4 OriginalWeight(Vector3 d)
    {
        Vector3 s=Vector3.Scale(d,new Vector3(16f,10.4f,18.9f));float w=1-Vector3.Dot(d,s);
        if(w<=0)return Vector4.zero;Vector3 g=-4*w*s;return new(g.x,g.y,g.z,w*w);
    }
    static void OriginalAdvance(ref float x,ref float v,float dt)
    {
        v=Math.Clamp(v,-2f,2f);v-=(250f*x+15f*v)*dt;x=Math.Clamp(x+v*dt,-.060f,.060f);
        if(Math.Abs(x)<.00018f && Math.Abs(v)<.003f)x=v=0;
    }
    static void Main(string[] args)
    {
        string assets=args[0],output=args[1];Directory.CreateDirectory(output);
        var pillow=Read(Path.Combine(assets,"coop/14-boo-hug-pillow/model.bvb"), out float pillowHeight);
        var statue=Read(Path.Combine(assets,"06-cast-iron-boobee/model.bvb"), out _);
        var shape=SheetSwayShape.Pillow;
        int left=0,right=0,protectedPoints=0;float minimumJacobian=float.MaxValue,maxDisplacement=0;
        float peak=SheetSwayShape.MaxOffset*SheetSwayShape.VisualMultiplier;
        var poses=new List<object>();
        foreach(var pose in new (string name,float left,float right)[]{("rest",0f,0f),("impact",-peak,-peak),("twist",-peak,peak),("rebound",peak,peak),("other-twist",peak,-peak)})
        {
            var positions=new List<float[]>();var normals=new List<float[]>();var seams=new Dictionary<(float,float,float),Vector3>();
            foreach(var vertex in pillow)
            {
                Vector3 p=vertex.Position,n=vertex.Normal;
                Vector4 a=shape.WeightAt(p-shape.LeftCenter),b=shape.WeightAt(p-shape.RightCenter);
                Vector4 field=pose.left*a+pose.right*b;
                if(pose.name=="impact"){if(a.w>0)left++;if(b.w>0)right++;}
                bool protectedPart=p.y>.68f || p.y<.03f || p.z>.06f || Math.Abs(p.x)>.44f;
                if(protectedPart){Need(a.w==0 && b.w==0,"Face/back/hem/wing included in chest mask");protectedPoints++;}
                minimumJacobian=Math.Min(minimumJacobian,1+field.y);
                Vector3 axis=Math.Abs(n.y)<.8f?new Vector3(0,1,0):new Vector3(1,0,0);
                Vector3 t=(axis-n*Vector3.Dot(axis,n)).normalized;
                SheetSwayShape.Deform(p,n,new Vector4(t.x,t.y,t.z,1),field,out Vector3 moved,out Vector3 normal,out Vector4 tangent);
                Need(float.IsFinite(moved.y)&&float.IsFinite(normal.x)&&float.IsFinite(tangent.y),"Non-finite deformation");
                Need(Math.Abs(normal.magnitude-1)<1e-4,"Invalid normal length");
                Need(Math.Abs(Vector3.Dot(normal,new Vector3(tangent.x,tangent.y,tangent.z)))<1e-4,"Tangent frame lost orthogonality");
                if(pose.name=="rest")Need(moved.Equals(p)&&normal.Equals(n),"Zero pose failed exact restore");
                var key=(p.x,p.y,p.z);if(seams.TryGetValue(key,out var other))Need(other.Equals(moved),"UV split opened a mesh seam");else seams.Add(key,moved);
                maxDisplacement=Math.Max(maxDisplacement,(moved-p).magnitude);
                Need(Math.Abs(moved.y)<=pillowHeight*.5f+.000001f,"Deformed pillow exceeds its packaged height");
                positions.Add(V(moved));normals.Add(V(normal));
            }
            poses.Add(new{pose.name,left=pose.left,right=pose.right,positions,normals});
        }
        Need(left>50 && right>50,"Chest mask does not cover both breasts");
        Need(minimumJacobian>.2f,"Deformation folds/inverts the sheet");
        Need(maxDisplacement>.04f && maxDisplacement<.12f,"Sway missing or excessive");
        foreach(var vertex in statue)
        foreach(var center in new[]{SheetSwayShape.Statue.LeftCenter,SheetSwayShape.Statue.RightCenter})
            Need(SheetSwayShape.Statue.WeightAt(vertex.Position-center).Equals(OriginalWeight(vertex.Position-center)),"Statue mask regressed");
        float settleTime=0,maximum=0;
        foreach(float dt in new[]{.01f,.02f,1f/60})
        {
            float x=0,v=-1.85f,oldX=0,oldV=v;
            for(int i=0;i<Math.Ceiling(3/dt);i++)
            {
                SheetSwayShape.Advance(ref x,ref v,dt);OriginalAdvance(ref oldX,ref oldV,dt);
                Need(x==oldX && v==oldV,"Existing statue spring regressed");
                maximum=Math.Max(maximum,Math.Abs(x));Need(Math.Abs(x)<=.060001f,"Spring exceeded displacement bound");
                if(x==0 && v==0 && settleTime==0)settleTime=i*dt;
            }
            Need(x==0 && v==0,"Sheet never settles at rest");
        }
        File.WriteAllText(Path.Combine(output,"mesh-poses.json"),JsonSerializer.Serialize(new{poses}));
        var report=new{success=true,scope="Actual shared C# deformation/spring with value-type fixture and current runtime meshes; no Unity callbacks or PhysX execution",vertices=pillow.Count,leftWeightedVertices=left,rightWeightedVertices=right,protectedPointsPerPose=protectedPoints/poses.Count,minimumJacobian,maxDisplacement,maximumSpringOffset=maximum,settleTimeSeconds=settleTime,statueWeightsAndSpringUnchanged=true,splitVertexSeamsPreserved=true,restPoseExact=true,animatedVisualsInsideOriginalSpawnBounds=true};
        string json=JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true});File.WriteAllText(Path.Combine(output,"sway-check.json"),json);Console.WriteLine(json);
    }
}
