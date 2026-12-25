using System;
using System.Collections.Generic;
using BetterGenshinImpact.Model;
using System.Threading;

namespace BetterGenshinImpact.Core.Script;

public class CancellationContext : Singleton<CancellationContext>
{
    private readonly object _sync = new();
    private List<CancellationTokenSource> _externalCtsList = new();
    public CancellationTokenSource Cts { get; private set; } = new();
    public bool IsManualStop { get; private set; }

    public CancellationToken Token => Cts.Token;

    public bool IsCancellationRequested
    {
        get
        {
            lock (_sync) 
            {
                return !disposed && Cts.IsCancellationRequested; 
            }
        }
    }

    private bool disposed;

    public void Set()
    {
        lock (_sync)
        {
            // 旧 linked CTS 不释放：在飞任务仍持有其令牌
            _externalCtsList.Clear();
            Cts = new CancellationTokenSource();
            IsManualStop = false;
            disposed = false;
        }
    }

    /// <summary>
    /// 把外部（如 JS 脚本）传入的取消令牌与全局令牌联动，
    /// 使 F11 / 全局停止仍能中断已传入自定义令牌的任务。
    /// </summary>
    public CancellationToken Register(CancellationToken externalToken)
    {
        lock (_sync)
        {
            if (!disposed)
            {
                var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token, externalToken);
                _externalCtsList.Add(linkedCts);
                return linkedCts.Token;
            }
        }
        return CancellationToken.None;
    }

    public void ManualCancel()
    {
        CancellationTokenSource cts;
        var externals = new List<CancellationTokenSource>();
        lock (_sync)
        {
            if (disposed)
            {
                return;
            }

            IsManualStop = true;
            cts = Cts;
            externals.AddRange(_externalCtsList);
            _externalCtsList.Clear();
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 并发 Clear 可能已释放 CTS，这里视为已取消/已清理。
        }

        foreach (var externalCts in externals)
        {
            try { externalCts.Cancel(); } catch (ObjectDisposedException) { }
            try { externalCts.Dispose(); } catch (ObjectDisposedException) { }
        }
    }

    public void Cancel()
    {
        CancellationTokenSource cts;
        lock (_sync)
        {
            if (disposed)
            {
                return;
            }

            cts = Cts;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 并发 Clear 可能已释放 CTS，这里视为已取消/已清理。
        }
    }

    public void Clear()
    {
        CancellationTokenSource cts;
        List<CancellationTokenSource> externals;
        lock (_sync)
        {
            if (disposed)
            {
                return;
            }

            cts = Cts;
            externals = _externalCtsList;
            _externalCtsList = new List<CancellationTokenSource>();
            disposed = true;
        }

        try { cts.Dispose(); } catch (ObjectDisposedException) { }
        foreach (var externalCts in externals)
        {
            try { externalCts.Dispose(); } catch (ObjectDisposedException) { }
        }
    }
}
