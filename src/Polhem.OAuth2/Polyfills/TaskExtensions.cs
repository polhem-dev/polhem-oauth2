namespace Polhem.OAuth2
{
    /// <summary>
    /// Adds <c>Task.WaitAsync</c>, which netstandard2.0 does not have.
    /// </summary>
    /// <remarks>
    /// The netstandard2.0 build compiles this class, and the project file excludes it from the other targets.
    /// </remarks>
    internal static class TaskExtensions
    {
        /// <summary>
        /// Waits for a task until a token is canceled. The task itself goes on.
        /// </summary>
        /// <param name="task">The task.</param>
        /// <param name="cancellationToken">Ends the wait.</param>
        /// <returns>A task that completes as <paramref name="task"/> does.</returns>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled first.</exception>
        public static async Task WaitAsync(this Task task, CancellationToken cancellationToken)
        {
            if (!task.IsCompleted && cancellationToken.CanBeCanceled)
            {
                var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (cancellationToken.Register(() => canceled.TrySetResult(true)))
                {
                    if (await Task.WhenAny(task, canceled.Task).ConfigureAwait(false) != task)
                        throw new OperationCanceledException(cancellationToken);
                }
            }
            await task.ConfigureAwait(false);
        }

        /// <summary>
        /// Waits for a task with a result until a token is canceled. The task itself goes on.
        /// </summary>
        /// <typeparam name="T">The type of the result.</typeparam>
        /// <param name="task">The task.</param>
        /// <param name="cancellationToken">Ends the wait.</param>
        /// <returns>The result of <paramref name="task"/>.</returns>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled first.</exception>
        public static async Task<T> WaitAsync<T>(this Task<T> task, CancellationToken cancellationToken)
        {
            await ((Task)task).WaitAsync(cancellationToken).ConfigureAwait(false);
            return await task.ConfigureAwait(false);
        }
    }
}
