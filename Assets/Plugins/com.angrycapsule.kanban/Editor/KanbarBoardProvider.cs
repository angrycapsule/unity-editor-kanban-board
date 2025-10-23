#if UNITY_EDITOR
using com.angrycapsule.kanban.Runtime;
using UnityEditor;
using UnityEngine;

namespace com.angrycapsule.kanban.Editor
{
    public static class KanbanBoardProvider
    {
        public static KanbanBoard CreateBoardAsset(string path = "Assets/KanbanBoards")
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                string[] parts = path.Split('/');
                string accum = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    var next = $"{accum}/{parts[i]}";
                    if (!AssetDatabase.IsValidFolder(next))
                    {
                        AssetDatabase.CreateFolder(accum, parts[i]);
                    }
                    accum = next;
                }
            }
            KanbanBoard asset = ScriptableObject.CreateInstance<KanbanBoard>();
            string unique = AssetDatabase.GenerateUniqueAssetPath($"{path}/KanbanBoard.asset");
            AssetDatabase.CreateAsset(asset, unique);
            AssetDatabase.SaveAssets();
            Selection.activeObject = asset;
            return asset;
        }

        public static KanbanBoard PickBoard()
        {
            string path = EditorUtility.OpenFilePanel("Select Kanban Board", "Assets", "asset");
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }
            string rel = "Assets" + path.Replace(Application.dataPath, "");
            return AssetDatabase.LoadAssetAtPath<KanbanBoard>(rel);
        }
    }
}
#endif