using System;
using UnityEngine;

namespace com.angrycapsule.kanban.Runtime
{
    [Serializable]
    public class AssetRef
    {
        [SerializeField] private string _guid;
        
        public string Guid => _guid;

#if UNITY_EDITOR
        public UnityEngine.Object Load()
        {
            if (string.IsNullOrEmpty(_guid))
            {
                return null;
            }
            
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(_guid);
            return UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
        }
        public void Set(UnityEngine.Object obj)
        {
            if (!obj)
            {
                _guid = null;
                return;
            }
            
            string path = UnityEditor.AssetDatabase.GetAssetPath(obj);
            _guid = UnityEditor.AssetDatabase.AssetPathToGUID(path);
        }
#endif
    }
}