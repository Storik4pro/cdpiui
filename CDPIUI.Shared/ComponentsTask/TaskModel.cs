using System;
using System.Collections.Generic;
using System.Threading;

namespace CDPIUI.Shared.ComponentsTask
{
    public class TaskModel<T> where T:IProcessService
    {
        internal SemaphoreSlim OperationLock { get; } = new(1, 1);
        public required string Id { get; set; }
        public required T ProcessManager { get; set; }
        public bool? IsSetupComplete { get; set; }
    }
}
