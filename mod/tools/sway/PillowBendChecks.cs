using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BoobeesValuables;
using UnityEngine;
static class PillowBendChecks
{
    record Vertex(Vector3 Position,Vector3 Normal);
    static void Need(bool b,string message){if(!b)throw new Exception(message);}
    static void Main(string[] args)
    {
        var vertices=new List<Vertex>();using(var r=new BinaryReader(File.OpenRead(args[0])))
        {
            Need(new string(r.ReadChars(4))=="BVB1","BVB header");r.ReadBytes(12);int parts=r.ReadUInt16();
            for(int part=0;part<parts;part++)
            {
                r.ReadBytes(r.ReadUInt16());int mats=r.ReadUInt16();r.ReadBytes(mats*25);int count=r.ReadInt32();
                for(int i=0;i<count;i++){var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());var n=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());r.ReadBytes(8);vertices.Add(new(p,n));}
                for(int i=0;i<mats;i++)r.ReadBytes(r.ReadInt32()*4);
            }
        }
        float minimumJacobian=float.MaxValue,maximumDisplacement=0;
        foreach(var bend in new[]{new Vector3(.4f,0,0),new Vector3(-.4f,0,0),new Vector3(0,0,.4f),new Vector3(0,0,-.4f),new Vector3(.28f,0,.28f),new Vector3(0,-.4f,0),new Vector3(0,.4f,0),new Vector3(.24f,-.28f,0),new Vector3(0,-.28f,.24f)})
        foreach(bool two in new[]{false,true})
        {
            var shape=new PillowBendShape(bend,.55f,-.55f,two);
            foreach(float y in two?new[]{.55f,-.55f}:new[]{.55f})
            {
                var support=new Vector3(.15f,y,-.18f);Need((shape.MapPoint(support)-support).magnitude<1e-6,"Support point drifted");
            }
            foreach(var vertex in vertices)
            {
                Vector3 p=vertex.Position,n=vertex.Normal;
                Vector3 axis=Math.Abs(n.y)<.8f?new Vector3(0,1,0):new Vector3(1,0,0);
                var t=(axis-n*Vector3.Dot(axis,n)).normalized;
                shape.Deform(p,n,new Vector4(t.x,t.y,t.z,1),out var moved,out var normal,out var tangent);
                minimumJacobian=Math.Min(minimumJacobian,shape.Jacobian(p));maximumDisplacement=Math.Max(maximumDisplacement,(moved-p).magnitude);
                Need(float.IsFinite(moved.x)&&float.IsFinite(normal.y)&&float.IsFinite(tangent.z),"Non-finite bend");
                Need(Math.Abs(normal.magnitude-1)<1e-4,"Normal length");
                Need(Math.Abs(Vector3.Dot(normal,new Vector3(tangent.x,tangent.y,tangent.z)))<1e-4,"Normal/tangent frame not orthogonal");
                Vector3 numerical=(shape.MapPoint(p+t*.0005f)-shape.MapPoint(p-t*.0005f)).normalized;
                Need(Vector3.Dot(numerical,new Vector3(tangent.x,tangent.y,tangent.z))>.999f,"Analytic tangent does not follow actual curved mesh");
            }
        }
        Need(minimumJacobian>.15f,"Beam folds at maximum load");Need(maximumDisplacement>.15f&&maximumDisplacement<.5f,"Missing/excessive whole-body bending");
        foreach(var gravity in new[]{new Vector3(0,-1,0),new Vector3(-.9f,-.4f,0),new Vector3(0,-.5f,.86f),new Vector3(.7f,.7f,0)})
        {
            var shape=new PillowBendShape(gravity.normalized*.35f,.5f,0,false);
            var axis=new Vector3(0,-1,0);var displacement=shape.MapPoint(axis)-axis;
            Need(Vector3.Dot(displacement.normalized,gravity.normalized)>.9999f,"Sag does not follow actual gravity direction");
        }
        foreach(float dt in new[]{.01f,.02f,1f/30})
        {
            Vector2 bend=Vector2.zero,speed=Vector2.zero;
            for(int frame=0;frame<200;frame++)PillowBendShape.Advance(ref bend,ref speed,new Vector2(.32f,0),dt);
            Need(Math.Abs(bend.x-.32f)<.001f,"Stationary held load returned to zero");
            for(int frame=0;frame<400;frame++)PillowBendShape.Advance(ref bend,ref speed,Vector2.zero,dt);
            Need(bend==Vector2.zero&&speed==Vector2.zero,"Released beam did not settle exactly");
        }
        string json=JsonSerializer.Serialize(new{success=true,vertices=vertices.Count,minimumJacobian,maximumDisplacement,supportPointsFixed=true,tangentFrameMatchesNumericalDerivative=true,gravityDirectionPreservedInThreeAxes=true,stationaryWeightSustainsBend=true,releasedRestExact=true,scope="Actual C# beam math and current mesh with arithmetic fixture; no Quaternion or PhysX simulation"},new JsonSerializerOptions{WriteIndented=true});File.WriteAllText(args[1],json);Console.WriteLine(json);
    }
}
