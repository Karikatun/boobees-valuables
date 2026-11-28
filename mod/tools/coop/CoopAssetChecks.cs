using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BoobeesValuables;
using UnityEngine;

internal static class CoopAssetChecks
{
    private static void Require(bool b,string message) { if(!b)throw new Exception(message); }
    private static Vector3 V(JsonElement e)=>new(e.GetProperty("x").GetSingle(),e.GetProperty("y").GetSingle(),e.GetProperty("z").GetSingle());
    private static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    private static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    private static bool Inside(Mesh m,Vector3 p)
    {
        for(int i=0;i<m.triangles.Length;i+=3)
        {
            Vector3 a=m.vertices[m.triangles[i]],b=m.vertices[m.triangles[i+1]],c=m.vertices[m.triangles[i+2]];
            Vector3 normal=Cross(b-a,c-a);float length=normal.magnitude;
            if(length>.00000001f && Dot(normal,p-a)>length*.0001f)return false;
        }
        return true;
    }
    private static object[] A(Vector3 p)=>new object[]{p.x,p.y,p.z};
    private static int Main(string[] args)
    {
        string folder=args[0];using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"catalog.json")));
        var rows=new List<object>();
        foreach(JsonElement item in doc.RootElement.GetProperty("items").EnumerateArray())
        {
            string id=item.GetProperty("id").GetString()!;
            Vector3 size=ReadMeshSize(Path.Combine(folder,id,"model.bvb"));
            var root=new GameObject(id).transform;new GameObject("Boobees Visuals").transform.SetParent(root,false);
            var hitboxes=new GameObject("Boobees Hitboxes").transform;hitboxes.SetParent(root,false);
            var meshes=new List<Mesh>();int count=0;
            foreach(JsonElement shape in item.GetProperty("colliders").EnumerateArray())
            {
                Require(shape.GetProperty("type").GetString()=="hull","Unexpected collider type in authored data");
                var mesh=new Mesh{name=shape.GetProperty("name").GetString()!,vertices=shape.GetProperty("vertices").EnumerateArray().Select(V).ToArray(),triangles=shape.GetProperty("triangles").EnumerateArray().Select(v=>v.GetInt32()).ToArray()};
                Require(mesh.triangles.Length/3<=255,"Convex face limit");
                foreach(Vector3 vertex in mesh.vertices)Require(float.IsFinite(vertex.x)&&float.IsFinite(vertex.y)&&float.IsFinite(vertex.z),"Invalid collision point");
                mesh.RecalculateBounds();meshes.Add(mesh);var child=new GameObject(mesh.name);child.transform.SetParent(hitboxes,false);
                var collider=child.AddComponent<MeshCollider>();collider.sharedMesh=mesh;collider.convex=true;collider.contactOffset=.001f;count++;
                // Every authored vertex must be inside the hull's outward planes.
                foreach(Vector3 point in mesh.vertices)Require(Inside(mesh,point),id+" inverted/non-convex collider: "+mesh.name);
            }
            if(id=="15-boo-bidons")
            {
                foreach(JsonElement cup in item.GetProperty("cups").EnumerateArray())
                {
                    Vector3 bottom=V(cup.GetProperty("bottom"));float h=cup.GetProperty("height").GetSingle();
                    float radius=cup.GetProperty("radius").GetSingle();
                    foreach(float fraction in new[]{.05f,.5f,.82f,1.02f})
                    for(int sample=0;sample<17;sample++)
                    {
                        double angle=sample*Math.PI/8;float distance=sample==16?0:radius*.90f;
                        float xScale=cup.TryGetProperty("xScale",out var scale)?scale.GetSingle():1;
                        Vector3 point=bottom+Vector3.up*(h*fraction)+new Vector3(distance*xScale*(float)Math.Cos(angle),0,distance*(float)Math.Sin(angle));
                        foreach(Mesh mesh in meshes)Require(!Inside(mesh,point),"Cup interior blocked by "+mesh.name+" at "+fraction);
                    }
                }
            }
            var type=Enum.Parse<ValuableVolume.Type>(item.GetProperty("volume").GetString()!);
            Vector3 offset=PropPlacement.Align(root,size,type,out Bounds bounds);Vector3 envelope=PropPlacement.EnvelopeSize(type);
            Require(bounds.min.y>=.00999f && bounds.max.y<=envelope.y+.00001f,"Height clearance");
            Require(bounds.min.z>=-.00001f && bounds.max.z<=envelope.z+.00001f,"Depth clearance");
            Require(bounds.min.x>=-envelope.x/2-.00001f && bounds.max.x<=envelope.x/2+.00001f,"Width clearance");
            rows.Add(new{id,colliders=count,category=type.ToString(),size=A(size),offset=A(offset),contentMin=A(bounds.min),contentMax=A(bounds.max)});
        }
        Require(rows.Count==5,"Five new assets required");
        var photoRoot=new GameObject("Boobees Instant Photo").transform;
        new GameObject("Boobees Visuals").transform.SetParent(photoRoot,false);
        var paperBoxes=new GameObject("Boobees Hitboxes").transform;paperBoxes.SetParent(photoRoot,false);
        var paper=new GameObject("Photo paper");paper.transform.SetParent(paperBoxes,false);
        var paperCollider=paper.AddComponent<BoxCollider>();paperCollider.size=new Vector3(.2f,.24f,.006f);paperCollider.contactOffset=.001f;
        Vector3 photoOffset=PropPlacement.Align(photoRoot,paperCollider.size,ValuableVolume.Type.Small,out Bounds photoBounds);
        rows.Add(new{id="generated-photo",colliders=1,category="Small",size=A(paperCollider.size),offset=A(photoOffset),contentMin=A(photoBounds.min),contentMax=A(photoBounds.max)});
        // A 24 cm photo plus the native floor/contact clearance exceeds Tiny's 25 cm height.
        photoRoot.Find("Boobees Visuals").localPosition=Vector3.zero;paperBoxes.localPosition=Vector3.zero;
        bool tinyRejected=false;try{PropPlacement.Align(photoRoot,paperCollider.size,ValuableVolume.Type.Tiny,out _);}catch(InvalidDataException){tinyRejected=true;}
        Require(tinyRejected,"Paper was incorrectly classed as Tiny");
        if(args.Length>2)
        {
            using var native=JsonDocument.Parse(File.ReadAllText(args[2]));
            foreach(var type in new[]{ValuableVolume.Type.Tiny,ValuableVolume.Type.Small,ValuableVolume.Type.Medium,ValuableVolume.Type.Big,ValuableVolume.Type.Wide,ValuableVolume.Type.Tall})
            {
                var values=native.RootElement.GetProperty("envelopes").GetProperty(type.ToString()).EnumerateArray().Select(v=>v.GetSingle()).ToArray();
                Vector3 current=PropPlacement.EnvelopeSize(type);Require((current-new Vector3(values[0],values[1],values[2])).magnitude<.00001f,"Native category changed: "+type);
            }
        }
        string json=JsonSerializer.Serialize(new{success=true,gameLaunched=false,scope="Actual PropPlacement C# with managed scene fixture and exported mesh/collider metadata; no Unity, PhysX or Photon execution",cupCenterPathsOpen=true,convexFaceLimitPassed=true,items=rows},new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(args[1],json);Console.WriteLine(json);return 0;
    }

    private static Vector3 ReadMeshSize(string path)
    {
        using var reader=new BinaryReader(File.OpenRead(path));
        Require(new string(reader.ReadChars(4))=="BVB1","Mesh header");Vector3 size=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        int parts=reader.ReadUInt16();Bounds? actual=null;
        for(int part=0;part<parts;part++)
        {
            reader.ReadBytes(reader.ReadUInt16());int materials=reader.ReadUInt16();reader.ReadBytes(materials*25);
            int vertices=reader.ReadInt32();
            for(int i=0;i<vertices;i++)
            {
                Vector3 point=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                Require(float.IsFinite(point.x)&&float.IsFinite(point.y)&&float.IsFinite(point.z),"Invalid visual vertex");
                var bounds=actual??new Bounds(point,Vector3.zero);bounds.Encapsulate(point);actual=bounds;reader.ReadBytes(20);
            }
            for(int m=0;m<materials;m++)reader.ReadBytes(reader.ReadInt32()*4);
        }
        Require(reader.BaseStream.Position==reader.BaseStream.Length,"Unexpected mesh payload");
        Require(actual.HasValue && (actual.Value.size-size).magnitude<.00001f && actual.Value.center.magnitude<.00001f,"Visual mesh exceeds declared centered bounds");
        return size;
    }
}
