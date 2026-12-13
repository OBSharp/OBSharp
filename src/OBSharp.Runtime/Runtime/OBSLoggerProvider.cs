using Microsoft.Extensions.Logging;

namespace OBSharp.Runtime;

/// <summary>
/// OBS 日志提供程序。
/// </summary>
internal sealed class OBSLoggerProvider(string pluginId) : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    internal IExternalScopeProvider Scopes => _scopes;

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public ILogger CreateLogger(string categoryName) => new OBSLogger(pluginId, categoryName, this);

    public void Dispose()
    {
    }
}
