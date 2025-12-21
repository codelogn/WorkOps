using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Interface for app component execution
/// </summary>
public interface IAppComponent
{
    /// <summary>
    /// Executes the component with the given inputs
    /// </summary>
    /// <param name="inputs">Input variables from previous steps</param>
    /// <param name="configuration">Component-specific configuration (JSON)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Dictionary of output variables</returns>
    Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default);
}
