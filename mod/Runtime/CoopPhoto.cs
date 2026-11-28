using System;
using System.Collections.Generic;
using System.Linq;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Rendering;

namespace BoobeesValuables
{
    internal static class AvatarPhoto
    {
        // A mesh-only portrait avoids changing local-player visibility or cloning gameplay scripts.
        internal static byte[] Capture(PlayerAvatar avatar)
        {
            if (!avatar || !avatar.playerAvatarVisuals)
                throw new InvalidOperationException("The last carrier has no avatar visuals.");
            const int layer = 30;
            var group = new GameObject("Boobees temporary portrait");
            var baked = new List<Mesh>();
            RenderTexture? target = null;
            Texture2D? pixels = null;
            Camera? portraitCamera = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                var renderers = avatar.playerAvatarVisuals.GetComponentsInChildren<Renderer>(true)
                    .Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
                if (renderers.Length == 0) throw new InvalidOperationException("Avatar portrait has no meshes.");
                Vector3 head = avatar.playerAvatarVisuals.headLookAtTransform.position;
                Vector3 studio = new Vector3(2000, 2000, 2000);
                int copied = 0;
                foreach (Renderer source in renderers)
                {
                    Mesh? mesh;
                    if (source is SkinnedMeshRenderer skin)
                    {
                        mesh = new Mesh(); skin.BakeMesh(mesh); baked.Add(mesh);
                    }
                    else
                    {
                        var filter = source.GetComponent<MeshFilter>();
                        if (!filter || !filter.sharedMesh) continue;
                        mesh = filter.sharedMesh;
                    }
                    var copy = new GameObject(source.name) { layer = layer };
                    copy.transform.SetParent(group.transform, false);
                    copy.transform.position = source.transform.position - head + studio;
                    copy.transform.rotation = source.transform.rotation;
                    copy.transform.localScale = source.transform.lossyScale;
                    copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = copy.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = source.sharedMaterials;
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                    var properties = new MaterialPropertyBlock();
                    source.GetPropertyBlock(properties); renderer.SetPropertyBlock(properties);
                    copied++;
                }
                if (copied == 0) throw new InvalidOperationException("Avatar portrait contains no usable mesh.");
                var cameraObject = new GameObject("Boobees portrait camera");
                cameraObject.transform.SetParent(group.transform, false);
                var camera = cameraObject.AddComponent<Camera>();
                portraitCamera = camera;
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.12f, .15f, .19f);
                camera.cullingMask = 1 << layer;
                camera.fieldOfView = 42;
                camera.nearClipPlane = .02f;
                camera.farClipPlane = 4;
                camera.transform.position = studio + avatar.transform.forward * .95f + Vector3.up * .08f;
                camera.transform.LookAt(studio - Vector3.up * .06f);
                var lightObject = new GameObject("Boobees portrait light");
                lightObject.transform.SetParent(group.transform, false);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.cullingMask = 1 << layer;
                light.intensity = 1.3f;
                light.transform.rotation = camera.transform.rotation * Quaternion.Euler(25, -25, 0);
                target = RenderTexture.GetTemporary(128, 128, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(128, 128, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
                pixels.Apply(false, false);
                byte[] jpeg = pixels.EncodeToJPG(65);
                if (jpeg.Length == 0 || jpeg.Length > 32768)
                    throw new InvalidOperationException("Portrait encoder returned an invalid payload.");
                return jpeg;
            }
            finally
            {
                RenderTexture.active = previous;
                // Damage can originate in physics callbacks. Deferred cleanup is legal there;
                // detach the pooled target immediately and disable the temporary light first.
                if(portraitCamera)portraitCamera!.targetTexture=null;
                group.SetActive(false);
                UnityEngine.Object.Destroy(group);
                if (target) RenderTexture.ReleaseTemporary(target);
                if (pixels) UnityEngine.Object.Destroy(pixels);
                foreach (Mesh mesh in baked) UnityEngine.Object.Destroy(mesh);
            }
        }
    }

    public sealed class BooPhotoCard : MonoBehaviourPun
    {
        public MeshRenderer Picture = null!;
        private bool initialized;
        private Texture2D? pictureTexture;
        private Material? pictureMaterial;
        private Vector3? launchVelocity;
        private float launchDeadline;

        internal void Eject(Vector3 velocity){launchVelocity=velocity;launchDeadline=Time.time+1;}

        private void FixedUpdate()
        {
            if(!launchVelocity.HasValue)return;
            if(Time.time>launchDeadline){launchVelocity=null;return;}
            var body=GetComponent<Rigidbody>();
            if(!body || body.isKinematic)return;
            body.linearVelocity=launchVelocity.Value;launchVelocity=null;
        }

        internal void Initialize(byte[] jpeg)
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer()) throw new InvalidOperationException("Only the host prints photos.");
            ApplyImage(jpeg);
            if (SemiFunc.IsMultiplayer()) photonView.RPC(nameof(InitializePhotoRPC), RpcTarget.OthersBuffered, jpeg);
            CoopValue.InitializePhoto(GetComponent<ValuableObject>());
        }

        [PunRPC]
        private void InitializePhotoRPC(byte[] jpeg, PhotonMessageInfo info)
        {
            if (!SemiFunc.MasterOnlyRPC(info) || initialized) return;
            ApplyImage(jpeg);
        }

        private void ApplyImage(byte[] jpeg)
        {
            if (jpeg == null || jpeg.Length == 0 || jpeg.Length > 32768) throw new InvalidOperationException("Invalid photo payload.");
            var portrait = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                if (!portrait.LoadImage(jpeg, false) || portrait.width != 128 || portrait.height != 128)
                    throw new InvalidOperationException("Invalid photo dimensions.");
                pictureTexture = MakePrint(portrait);
                pictureMaterial = new Material(Picture.sharedMaterial) { name = "Boobees individual photo" };
                pictureMaterial.mainTexture = pictureTexture;
                // Keep a physical print legible in dark rooms without adding scene lights.
                pictureMaterial.SetTexture("_EmissionMap",pictureTexture);
                pictureMaterial.SetColor("_EmissionColor",Color.white*.85f);
                pictureMaterial.EnableKeyword("_EMISSION");
                pictureMaterial.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
                Picture.sharedMaterial = pictureMaterial;
                initialized = true;
                CoopValue.InitializePhoto(GetComponent<ValuableObject>());
            }
            finally { Destroy(portrait); }
        }

        private static Texture2D MakePrint(Texture2D portrait)
        {
            var result = new Texture2D(160, 192, TextureFormat.RGB24, false);
            var pixels = new Color32[160 * 192];
            Color32 ivory = new Color32(237, 225, 194, 255), gold = new Color32(232, 165, 24, 255), black = new Color32(32, 30, 27, 255);
            for (int y = 0; y < 192; y++)
                for (int x = 0; x < 160; x++)
                    pixels[y*160+x] = x < 8 || x >= 152 ? (((x+y)/12)%2 == 0 ? gold : black) : ivory;
            Color32[] face = portrait.GetPixels32();
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++) pixels[(y+48)*160+x+16] = face[y*128+x];
            // Five-by-seven Cyrillic pixel lettering: ПОПАЛСЯ!
            string[] glyphs = {"11111100011000110001100011000110001", "01110100011000110001100011000101110", "11111100011000110001100011000110001", "01110100011000111111100011000110001", "00111010011000110001100011000110001", "01111100001000010000100001000001111", "01111100011000101111001010100110001", "00100001000010000100001000000000100"};
            for (int letter=0;letter<glyphs.Length;letter++)
                for(int row=0;row<7;row++) for(int col=0;col<5;col++)
                    if(glyphs[letter][row*5+col]=='1')
                        for(int dy=0;dy<2;dy++)for(int dx=0;dx<2;dx++)
                            pixels[(16+(6-row)*2+dy)*160+32+letter*12+col*2+dx]=black;
            result.SetPixels32(pixels); result.Apply(false, true); return result;
        }

        private void OnDestroy()
        {
            if (pictureTexture) Destroy(pictureTexture);
            if (pictureMaterial) Destroy(pictureMaterial);
        }
    }
}
