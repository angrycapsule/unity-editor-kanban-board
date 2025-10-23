using System;
using System.Collections.Generic;

namespace com.angrycapsule.kanban.Runtime
{
    [Serializable]
    public class KanbanColumn
    {
        public string ID = Guid.NewGuid().ToString("N");
        public string Name = "New Column";
        public List<KanbanCard> Cards = new();
    }
}