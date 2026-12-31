using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CDPIUI.Shared.ComponentsTask
{
    /// <summary>
    /// Default tasks management service for <see cref="IProcessService"/>
    /// </summary>
    /// <typeparam name="T">Process service</typeparam>
    public class TasksManageService<T> where T : IProcessService, new()
    {
        private readonly List<TaskModel<T>> tasks = [];

        // Pipe callbacks can change the list while a UI or an async operation enumerates it.
        public IReadOnlyList<TaskModel<T>> Tasks
        {
            get { lock (tasks) return tasks.ToArray(); }
        }

        /// <summary>
        /// Invokes where some task added or removed
        /// </summary>
        public Action? TaskListUpdated;

        /// <summary>
        /// Invokes when task with <see cref="string"/> Id changed <see cref="bool"/> State
        /// </summary>
        public Action<Tuple<string, bool>>? TaskStateUpdated;

        /// <summary>
        /// Invokes when task with <see cref="string"/> Id changes <see cref="bool"/> SetupState
        /// </summary>
        public Action<Tuple<string, bool>>? TaskSetupStateUpdated;

        /// <summary>
        /// Show error message for task id.
        /// </summary>
        public Action<string>? ShowErrorMessageForTaskId;

        public TasksManageService() { }

        public Task<TaskModel<T>?> GetTaskFromId(string id)
        {
            lock (tasks)
                return Task.FromResult<TaskModel<T>?>(tasks.FirstOrDefault(task => task.Id == id));
        }

        private TaskModel<T> GetOrAddTask(string id, out bool added, bool? setupComplete = null)
        {
            TaskModel<T> task;
            lock (tasks)
            {
                var existing = tasks.FirstOrDefault(t => t.Id == id);
                added = existing == null;
                if (existing != null)
                {
                    if (setupComplete.HasValue) existing.IsSetupComplete = setupComplete;
                    return existing;
                }

                T processManager = new() { Id = id };
                processManager.ProcessStateChanged += HandleProcessStateUpdate;
                processManager.ShowErrorMessageWindow += HandleShowErrorMessageWindow;
                task = new() { Id = id, ProcessManager = processManager, IsSetupComplete = setupComplete };
                tasks.Add(task);
            }

            TaskListUpdated?.Invoke();
            return task;
        }

        public void AddNewTask(string id) => GetOrAddTask(id, out _);

        public Task CreateAndRunNewTask(string id) =>
            StartTaskAsync(id, process => process.StartProcess());

        public virtual Task CreateAndRunNewTask(string id, string executable, string args) =>
            StartTaskAsync(id, process => process.StartProcess(executable, args));

        public Task CreateAndRunNewTask(string id, string args) =>
            StartTaskAsync(id, process => process.StartProcess(args, null));

        private async Task StartTaskAsync(string id, Func<T, Task> start)
        {
            var task = GetOrAddTask(id, out bool added);
            await task.OperationLock.WaitAsync();
            try
            {
                if (!added) await task.ProcessManager.StopProcess();
                await start(task.ProcessManager);
            }
            finally { task.OperationLock.Release(); }
        }

        public void SetTaskStatus(string id, bool isSetupComplete)
        {
            GetOrAddTask(id, out _, isSetupComplete);
            TaskSetupStateUpdated?.Invoke(Tuple.Create(id, isSetupComplete));
        }

        /// <summary>
        /// Apply setup status to all existed tasks
        /// </summary>
        /// <param name="status">Target status</param>
        public async void ApplyStatusToAllTasks(bool status)
        {
            foreach (var task in Tasks)
            {
                task.IsSetupComplete = status;
                TaskSetupStateUpdated?.Invoke(Tuple.Create(task.Id, status));
            }

            await Task.CompletedTask;
        }

        /// <summary>
        /// Stop task asynchronously
        /// </summary>
        /// <param name="id">Task Id</param>
        /// <returns></returns>
        public async Task StopTask(string id)
        {
            var task = await GetTaskFromId(id);
            if (task != null) await StopTaskAsync(task);
        }

        private static async Task StopTaskAsync(TaskModel<T> task)
        {
            await task.OperationLock.WaitAsync();
            try { await task.ProcessManager.StopProcess(); }
            finally { task.OperationLock.Release(); }
        }

        public async Task StopAndRemoveTaskAsync(string id)
        {
            TaskModel<T>? task;
            lock (tasks)
            {
                task = tasks.FirstOrDefault(t => t.Id == id);
                if (task == null) return;
                tasks.Remove(task);
                task.ProcessManager.ProcessStateChanged -= HandleProcessStateUpdate;
                task.ProcessManager.ShowErrorMessageWindow -= HandleShowErrorMessageWindow;
            }
            try { await StopTaskAsync(task); }
            finally { TaskListUpdated?.Invoke(); }
        }

        /// <summary>
        /// Restart task asynchronously
        /// </summary>
        /// <param name="id">Task Id</param>
        /// <returns></returns>
        public async Task RestartTask(string id)
        {
            var existTask = await GetTaskFromId(id);
            if (existTask != null)
            {
                await existTask.OperationLock.WaitAsync();
                try { await existTask.ProcessManager.RestartProcess(); }
                finally { existTask.OperationLock.Release(); }
            }
        }


        /// <summary>
        /// Stop all tasks asynchronously
        /// </summary>
        public async Task StopAllTasks()
        {
            foreach (var task in Tasks)
                await StopTaskAsync(task);
        }

        /// <summary>
        /// Is task wuth <see cref="string"/> Id runned
        /// </summary>
        /// <param name="id">Task Id</param>
        /// <returns>true if runned, otherwise false</returns>
        public async Task<bool> IsTaskRunned(string id)
        {
            var task = await GetTaskFromId(id);
            if (task == null) return false;

            return task.ProcessManager.IsProcessRunning;
        }

        private void HandleProcessStateUpdate(Tuple<string, bool> tuple)
        {
            TaskStateUpdated?.Invoke(tuple);
        }
        private void HandleShowErrorMessageWindow(string id)
        {
            ShowErrorMessageForTaskId?.Invoke(id);
        }
    }
}
