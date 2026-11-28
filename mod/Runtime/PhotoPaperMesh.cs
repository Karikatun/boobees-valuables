using UnityEngine;

namespace BoobeesValuables
{
    internal static class PhotoPaperMesh
    {
        internal static Mesh Create()
        {
            // Opposing faces need separate vertices; sharing cancels their normals.
            var mesh=new Mesh
            {
                name="Boobees photo card",
                vertices=new[]{new Vector3(-.1f,-.12f,0),new Vector3(.1f,-.12f,0),new Vector3(.1f,.12f,0),new Vector3(-.1f,.12f,0),
                    new Vector3(-.1f,-.12f,0),new Vector3(.1f,-.12f,0),new Vector3(.1f,.12f,0),new Vector3(-.1f,.12f,0)},
                uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1),
                    new Vector2(1,0),new Vector2(0,0),new Vector2(0,1),new Vector2(1,1)},
                normals=new[]{new Vector3(0,0,-1),new Vector3(0,0,-1),new Vector3(0,0,-1),new Vector3(0,0,-1),
                    new Vector3(0,0,1),new Vector3(0,0,1),new Vector3(0,0,1),new Vector3(0,0,1)},
                triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7}
            };
            mesh.RecalculateBounds();return mesh;
        }
    }
}
