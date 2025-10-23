using System;
using System.Collections.Generic;
using UnityEngine;

namespace com.angrycapsule.kanban.Runtime
{
    [Serializable]
    public class KanbanCard
    {
        public string ID;
        public string Title;
        [TextArea(3, 10)] public string Description;
        public float EstimateHours;
        public Priority Priority = Priority.Normal;
        public TaskType Type = TaskType.Task;
        public TaskStatus Status = TaskStatus.Todo;
        public string Assignee; // executor name (null/empty for unassigned)
        public List<AssetRef> Attachments = new();

        public KanbanCard(string title)
        {
            ID = Guid.NewGuid().ToString("N");
            Title = title;
        }
    }
}