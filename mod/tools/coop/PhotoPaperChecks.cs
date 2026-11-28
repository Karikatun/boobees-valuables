using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using BoobeesValuables;
using UnityEngine;

internal static class PhotoPaperChecks
{
    static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    static void Need(bool b,string message){if(!b)throw new Exception(message);}
    static Vector3[] Accumulated(Mesh m)
    {
        var normals=new Vector3[m.vertices.Length];
        for(int i=0;i<m.triangles.Length;i+=3)
        {
            int a=m.triangles[i],b=m.triangles[i+1],c=m.triangles[i+2];
            var n=Cross(m.vertices[b]-m.vertices[a],m.vertices[c]-m.vertices[a]);
            normals[a]+=n;normals[b]+=n;normals[c]+=n;
        }
        return normals;
    }
    static int Main(string[] args)
    {
        var actual=PhotoPaperMesh.Create();
        var old=new Mesh{vertices=actual.vertices.Take(4).ToArray(),triangles=new[]{0,2,1,0,3,2,0,1,2,0,2,3}};
        Need(Accumulated(old).All(n=>n.magnitude<1e-7),"Old cancellation did not reproduce");
        Need(actual.vertices.Length==8 && actual.uv.Length==8 && actual.normals.Length==8,"Face data incomplete");
        var newNormals=Accumulated(actual);
        for(int i=0;i<8;i++)
        {
            Need(Math.Abs(actual.normals[i].magnitude-1)<1e-6,"Non-unit print normal");
            Need(Dot(newNormals[i],actual.normals[i])>0,"Normal opposes its face");
        }
        Need(actual.normals[0].z<0 && actual.normals[4].z>0,"Back/front normals not separated");
        Need(actual.uv[4].x==1 && actual.uv[5].x==0,"Back print should remain readable");
        Need(Math.Abs(actual.bounds.size.x-.2f)<1e-6 && Math.Abs(actual.bounds.size.y-.24f)<1e-6,"Card size changed");
        string json=JsonSerializer.Serialize(new{success=true,oldZeroNormalsReproduced=true,independentFrontBackVertices=true,correctNormalsAndBackUvs=true,scope="Actual photo mesh builder in managed math fixture; not GPU rendering"},new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(args[0],json);Console.WriteLine(json);return 0;
    }
}
