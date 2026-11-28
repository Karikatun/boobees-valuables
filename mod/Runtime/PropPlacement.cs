using System;
using System.IO;
using UnityEngine;

namespace BoobeesValuables
{
    internal static class PropPlacement
    {
        // R.E.P.O. 0.5.1 DebugValuableMeshes: the marker is at the bottom/back of the volume.
        internal static Vector3 EnvelopeSize(ValuableVolume.Type type) => type switch
        {
            ValuableVolume.Type.Tiny => new Vector3(.25f, .25f, .25f),
            ValuableVolume.Type.Small => new Vector3(.5f, .5f, .5f),
            ValuableVolume.Type.Medium => new Vector3(.825f, 1f, .825f),
            ValuableVolume.Type.Big => new Vector3(1.25f, 1.5f, 1.25f),
            ValuableVolume.Type.Wide => new Vector3(3f, 2.4f, 1.2f),
            ValuableVolume.Type.Tall => new Vector3(2.4f, 3f, 1.2f),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Uncalibrated valuable volume.")
        };

        internal static Vector3 Align(Transform root, Vector3 modelSize, ValuableVolume.Type type,
            out Bounds contentBounds)
        {
            var visuals = root.Find("Boobees Visuals");
            var hitboxes = root.Find("Boobees Hitboxes");
            contentBounds = new Bounds(Vector3.zero, modelSize);
            Bounds clearance = contentBounds;
            foreach (Collider collider in hitboxes.GetComponentsInChildren<Collider>(true))
            {
                Bounds shape = ShapeBounds(collider);
                var inRoot = new Bounds(root.InverseTransformPoint(collider.transform.TransformPoint(shape.min)), Vector3.zero);
                for (int corner = 1; corner < 8; corner++)
                {
                    Vector3 point = shape.min;
                    if ((corner & 1) != 0) point.x = shape.max.x;
                    if ((corner & 2) != 0) point.y = shape.max.y;
                    if ((corner & 4) != 0) point.z = shape.max.z;
                    inRoot.Encapsulate(root.InverseTransformPoint(collider.transform.TransformPoint(point)));
                }
                contentBounds.Encapsulate(inRoot);
                // Include the existing contact skin without changing any collider property.
                inRoot.Expand(2f * collider.contactOffset);
                clearance.Encapsulate(inRoot);
            }

            Vector3 size = EnvelopeSize(type);
            Vector3 offset = new Vector3(-clearance.center.x, .01f - clearance.min.y,
                size.z * .5f - clearance.center.z);
            Vector3 low = clearance.min + offset;
            Vector3 high = clearance.max + offset;
            const float tolerance = .00001f;
            if (low.x < -size.x * .5f - tolerance || high.x > size.x * .5f + tolerance ||
                low.y < .01f - tolerance || high.y > size.y + tolerance ||
                low.z < -tolerance || high.z > size.z + tolerance)
                throw new InvalidDataException($"{root.name} does not fit its {type} spawn volume, including contact clearance.");

            visuals.localPosition = offset;
            hitboxes.localPosition = offset;
            contentBounds.center += offset;
            return offset;
        }

        private static Bounds ShapeBounds(Collider collider)
        {
            switch (collider)
            {
                case MeshCollider mesh:
                    return mesh.sharedMesh.bounds;
                case BoxCollider box:
                    return new Bounds(box.center, box.size);
                case SphereCollider sphere:
                    return new Bounds(sphere.center, Vector3.one * (2f * sphere.radius));
                case CapsuleCollider capsule:
                    Vector3 size = Vector3.one * (2f * capsule.radius);
                    size[capsule.direction] = Mathf.Max(capsule.height, size[capsule.direction]);
                    return new Bounds(capsule.center, size);
                default:
                    throw new InvalidDataException("Unsupported Boobees collider: " + collider.GetType().Name);
            }
        }
    }
}
