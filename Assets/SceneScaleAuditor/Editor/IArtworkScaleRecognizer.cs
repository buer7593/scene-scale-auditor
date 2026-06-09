using System.Collections.Generic;
using SceneScaleAuditor;
using UnityEngine;

namespace SceneScaleAuditor.Editor
{
    public interface IArtworkScaleRecognizer
    {
        IReadOnlyList<ArtworkScaleAnnotation> Recognize(Texture2D artwork, ReferenceScaleDatabase database);
    }

    public sealed class DatabaseArtworkScaleRecognizer : IArtworkScaleRecognizer
    {
        public IReadOnlyList<ArtworkScaleAnnotation> Recognize(Texture2D artwork, ReferenceScaleDatabase database)
        {
            var annotations = new List<ArtworkScaleAnnotation>();
            if (artwork == null || database == null)
            {
                return annotations;
            }

            foreach (var size in database.ObjectSizes)
            {
                annotations.Add(new ArtworkScaleAnnotation
                {
                    label = size.objectName,
                    expectedSizeMeters = size.realWorldSizeMeters,
                    sceneNameContains = string.IsNullOrWhiteSpace(size.aliases) ? size.objectName : size.aliases
                });
            }

            return annotations;
        }
    }
}
