using System.Collections.Generic;
using UnityEngine;

namespace com.angrycapsule.kanban.Runtime
{
    [CreateAssetMenu(menuName = "Kanban/Board", fileName = "KanbanBoard")]
    public class KanbanBoard : ScriptableObject
    {
        public string BoardName = "My Board";
        public List<KanbanColumn> Columns = new();
        // List of available assignees (executors) for tasks
        public List<string> Assignees = new();

#if UNITY_EDITOR
        public void MarkDirty()
        {
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif
    }
}