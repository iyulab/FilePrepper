namespace FilePrepper.Tasks;

public interface ITask
{
    string Name { get; }
    Task<bool> ExecuteAsync(TaskContext context);
    ITaskOption Options { get; }

    /// <summary>What the task read and wrote in its last run, also when it failed on the way; null before the first.</summary>
    TaskOutcome? Outcome { get; }
}