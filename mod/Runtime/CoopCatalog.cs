using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace BoobeesValuables
{
    [Serializable] internal sealed class CoopCatalog
    {
        public CoopAsset[] items=Array.Empty<CoopAsset>();

        internal static CoopCatalog Parse(string json)
        {
            // The shipped Unity player leaves this runtime-loaded DTO's items array empty
            // with JsonUtility. Use the managed serializer already provided by the game.
            var catalog=JsonConvert.DeserializeObject<CoopCatalog>(json);
            if(catalog==null || catalog.items==null || catalog.items.Length!=5 ||
                catalog.items.Any(i=>i==null || string.IsNullOrEmpty(i.kind) ||
                    float.IsNaN(i.minValue) || float.IsInfinity(i.minValue) || float.IsNaN(i.maxValue) || float.IsInfinity(i.maxValue) ||
                    i.minValue<=0 || i.maxValue<=i.minValue) ||
                catalog.items.Select(i=>i.kind).Distinct().Count()!=5)
                throw new InvalidDataException("The coop catalog must contain all five distinct valuables.");
            return catalog;
        }
    }

    [Serializable] internal sealed class CoopAsset
    {
        public string id="",name="",kind="",volume="";
        public float minValue=5000,maxValue=7000;
        public float mass=3;
        public Vector3 massCenter=Vector3.zero;
        public Vector3 lidHinge=Vector3.zero,springOrigin=Vector3.zero;
        public Vector3 beeOrigin=Vector3.zero;
        public Vector3 beeSocket=Vector3.zero;
        public CoopCameraFront? cameraFront = null;
        public float popTravel=.48f,springClosedScale=.08f,springRadialScale=1;
        public CoopShape[] colliders=Array.Empty<CoopShape>();
        public CoopCup[] cups=Array.Empty<CoopCup>();
    }
    [Serializable] internal sealed class CoopCameraFront
    {
        public Vector3 printSocket=Vector3.zero,flashCenter=Vector3.zero,flashNormal=Vector3.back;
        public Vector2 flashHalfSize=Vector2.zero;
    }
    [Serializable] internal sealed class CoopShape
    {
        public string name="",type="",part="";
        public Vector3 position=Vector3.zero,rotation=Vector3.zero,size=Vector3.one;
        public float radius=.1f,height=.2f;
        public int direction=1;
        public Vector3[] vertices=Array.Empty<Vector3>(); public int[] triangles=Array.Empty<int>();
    }
    [Serializable] internal sealed class CoopCup { public Vector3 bottom=Vector3.zero; public float radius=.1f,height=.3f,xScale=1; }
}
