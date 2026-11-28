using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using BoobeesValuables;

internal static class CoopCatalogChecks
{
    static void Need(bool value,string message){if(!value)throw new Exception(message);}
    static int Main(string[] args)
    {
        string json=File.ReadAllText(args[0]);var catalog=CoopCatalog.Parse(json);
        using var doc=JsonDocument.Parse(json);
        var input=doc.RootElement.GetProperty("items").EnumerateArray().ToArray();
        for(int i=0;i<input.Length;i++)
        {
            var a=input[i];var actual=catalog.items[i];
            Need(actual.id==a.GetProperty("id").GetString() && actual.kind==a.GetProperty("kind").GetString(),"Identity lost");
            Need(actual.volume==a.GetProperty("volume").GetString(),"Category lost");
            Need(actual.minValue==a.GetProperty("minValue").GetSingle() && actual.maxValue==a.GetProperty("maxValue").GetSingle(),"Value range lost");
            Need(actual.minValue>0 && actual.maxValue>actual.minValue,"A collectible has a fixed/invalid value");
            var shapes=a.GetProperty("colliders").EnumerateArray().ToArray();
            Need(actual.colliders.Length==shapes.Length,"Colliders lost");
            for(int j=0;j<shapes.Length;j++)
            {
                var expected=shapes[j];var shape=actual.colliders[j];
                Need(shape.name==expected.GetProperty("name").GetString(),"Shape name lost");
                Need(shape.triangles.SequenceEqual(expected.GetProperty("triangles").EnumerateArray().Select(v=>v.GetInt32())),"Triangles changed");
                var vertices=expected.GetProperty("vertices").EnumerateArray().ToArray();
                Need(shape.vertices.Length==vertices.Length,"Vertices lost");
                for(int k=0;k<vertices.Length;k++)
                {
                    var p=vertices[k];var v=shape.vertices[k];
                    Need(Math.Abs(v.x-p.GetProperty("x").GetSingle())<1e-6 && Math.Abs(v.y-p.GetProperty("y").GetSingle())<1e-6 && Math.Abs(v.z-p.GetProperty("z").GetSingle())<1e-6,"Vertex changed");
                }
            }
            Need(actual.cups.Length==a.GetProperty("cups").GetArrayLength(),"Liquid volumes lost");
            if(a.TryGetProperty("cameraFront",out var front))
            {
                Need(actual.cameraFront is not null,"Camera anchors lost");
                var layout=actual.cameraFront!;
                var socket=front.GetProperty("printSocket");
                var center=front.GetProperty("flashCenter");
                var normal=front.GetProperty("flashNormal");
                var size=front.GetProperty("flashHalfSize");
                Need(layout.printSocket.x==socket.GetProperty("x").GetSingle() &&
                    layout.printSocket.y==socket.GetProperty("y").GetSingle() &&
                    layout.printSocket.z==socket.GetProperty("z").GetSingle(),"Print slot changed");
                Need(layout.flashCenter.x==center.GetProperty("x").GetSingle() &&
                    layout.flashCenter.y==center.GetProperty("y").GetSingle() &&
                    layout.flashCenter.z==center.GetProperty("z").GetSingle(),"Flash panel position changed");
                Need(layout.flashNormal.x==normal.GetProperty("x").GetSingle() &&
                    layout.flashNormal.y==normal.GetProperty("y").GetSingle() &&
                    layout.flashNormal.z==normal.GetProperty("z").GetSingle(),"Flash panel normal changed");
                Need(layout.flashHalfSize.x==size.GetProperty("x").GetSingle() &&
                    layout.flashHalfSize.y==size.GetProperty("y").GetSingle(),"Flash panel dimensions changed");
            }
            else Need(actual.cameraFront is null,"Missing anchors must use the runtime fallback");
        }
        foreach(string invalid in new[]{"null","{}","{\"items\":null}","{\"items\":[null,null,null,null,null]}",json.Replace("\"kind\": \"Throne\"","\"kind\": \"Box\""),json.Replace("\"minValue\": 4500","\"minValue\": 6500")})
        {
            bool rejected=false;try{CoopCatalog.Parse(invalid);}catch(InvalidDataException){rejected=true;}Need(rejected,"Invalid catalog accepted");
        }
        var report=new{success=true,items=catalog.items.Select(i=>new{i.id,i.kind,i.volume,colliders=i.colliders.Length}),scope="Actual managed runtime parser and installed game Newtonsoft with a Unity value-type fixture; Unity JsonUtility failure recorded in attempt2-bepinex.log"};
        string output=JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true});File.WriteAllText(args[1],output);Console.WriteLine(output);return 0;
    }
}
