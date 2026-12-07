using OpenHdt.Database.Model;
using OpenHdt.Session;

namespace OpenHdt.Mcp.Hosting;

/// <summary>
/// The one session of the server: opened by the first tool and kept until the process ends; the adapter goes
/// only by <c>release_adapter</c>. The session is single-threaded and a client may call tools in parallel, so
/// calls go one at a time.
/// </summary>
internal sealed class SessionHost : IAsyncDisposable
{
    private readonly HdtSessionOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IHdtSession? _session;

    public SessionHost(HdtSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
    }

    /// <summary>The name of the CPU in the register database, for <c>cpu_info</c>.</summary>
    public string? CpuName(uint idcode) => _options.Database.FindCpu(idcode)?.Name;

    /// <summary>The register set of the CPU of the session, for names and the search.</summary>
    /// <exception cref="NotSupportedException">The database has no set for the CPU.</exception>
    public RegisterSetContent Set(IHdtSession session) =>
        _options.Database.LoadSet(session.Idcode)
            ?? throw new NotSupportedException($"unknown CPU {session.Idcode:X8}: no register set for it");

    /// <summary>Runs one tool on the session, opening it first; exceptions become tool errors (<see cref="ToolErrors"/>).</summary>
    public Task<string> RunAsync(Func<IHdtSession, CancellationToken, ValueTask<string>> call, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            _session ??= await HdtSession.OpenAsync(_options, ct);

            return await call(_session, ct);
        }, ct);

    /// <summary>Lets the adapter go; before the first tool there is nothing to let go and nothing is opened.</summary>
    public Task<string> ReleaseAsync(CancellationToken ct) =>
        GuardAsync(async () =>
        {
            if (_session is null || !_session.IsHeld)
                return "adapter was not held";

            await _session.ReleaseAsync(ct);

            return "adapter released";
        }, ct);

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
            await _session.DisposeAsync();

        _gate.Dispose();
    }

    private async Task<string> GuardAsync(Func<Task<string>> call, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await call();
        }
        catch (Exception e) when (ToolErrors.Translate(e) is { } error)
        {
            throw error;
        }
        finally
        {
            _gate.Release();
        }
    }
}
