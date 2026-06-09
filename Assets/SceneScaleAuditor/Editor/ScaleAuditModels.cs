using System;
using System.Collections.Generic;
using UnityEngine;

namespace SceneScaleAuditor.Editor
{
    [Serializable]
    public sealed class ArtworkScaleAnnotation
    {
        public string label = "Door";
        public Rect normalizedRect = new Rect(0.1f, 0.1f, 0.2f, 0.4f);
        public Vector3 expectedSizeMeters = new Vector3(0.9f, 2.1f, 0.05f);
        public string sceneNameContains = "door";
    }

    public sealed class ScaleAuditResult
    {
        public ArtworkScaleAnnotation Annotation;
        public GameObject MatchedObject;
        public Bounds WorldBounds;
        public Vector3 DeltaMeters;
        public Vector3 DeltaPercent;
        public float UniformScaleRatio;
        public string Status;
    }

    public sealed class ScaleAuditSettings
    {
        public Texture2D Artwork;
        public float WarningPercent = 10f;
        public float ErrorPercent = 25f;
        public bool IncludeInactive;
        public readonly List<ArtworkScaleAnnotation> Annotations = new List<ArtworkScaleAnnotation>();
    }
}
