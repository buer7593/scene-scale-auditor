using System;
using System.Collections.Generic;
using UnityEngine;

namespace SceneScaleAuditor
{
    [CreateAssetMenu(menuName = "场景比例检测/参考尺寸库", fileName = "参考尺寸库")]
    public sealed class ReferenceScaleDatabase : ScriptableObject
    {
        [SerializeField] private List<ReferenceObjectSize> objectSizes = new List<ReferenceObjectSize>();

        public IReadOnlyList<ReferenceObjectSize> ObjectSizes => objectSizes;
    }

    [Serializable]
    public sealed class ReferenceObjectSize
    {
        public string objectName = "Door";
        public Vector3 realWorldSizeMeters = new Vector3(0.9f, 2.1f, 0.05f);
        public string aliases = "door,gate";
    }
}
