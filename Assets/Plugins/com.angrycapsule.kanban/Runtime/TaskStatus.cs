using System;

namespace com.angrycapsule.kanban.Runtime
{
    [Serializable]
    public enum TaskStatus
    {
        Todo = 0,
        InProgress = 1,
        InTest = 2,
        Complete = 3
    }
}
