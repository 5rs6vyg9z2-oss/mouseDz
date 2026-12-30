using System;
using System.Windows.Forms;
namespace MouseDz {
sealed class UpdatePolling : IDisposable {
    internal const int IntervalMilliseconds=15*60*1000;
    readonly Timer timer, retry;
    readonly Action check;
    readonly int retryDelay;
    bool started,disposed, startupRecheck=true;
    int failures;
    DateTime blockedUntil;
    public UpdatePolling(Action check,int interval=IntervalMilliseconds,int retryDelay=20000) {
        this.check=check;
        this.retryDelay=retryDelay;
        timer=new Timer{Interval=interval};
        timer.Tick+=(s,e)=>Run();
        retry=new Timer();
        retry.Tick+=(s,e)=>{retry.Stop();Run();};
    }
    internal bool CanCheck {get{return !disposed && DateTime.UtcNow>=blockedUntil;}}
    void Run() {
        if (CanCheck) check();
        else if (!disposed) StartRetry((blockedUntil-DateTime.UtcNow).TotalMilliseconds);
    }
    public void Start() {
        if(started||disposed)return;
        started=true;timer.Start();Run();
    }
    internal void Schedule(bool failed,DateTime? nextAllowed) {
        if (disposed) return;
        retry.Stop();
        double delay;
        if (nextAllowed.HasValue) {
            blockedUntil=nextAllowed.Value;
            delay=(blockedUntil-DateTime.UtcNow).TotalMilliseconds;
        } else if (failed) {
            if (++failures>3) return;
            delay=(long)retryDelay << (failures-1);
        } else {
            failures=0;
            if (!startupRecheck) return;
            startupRecheck=false;
            delay=retryDelay;
        }
        StartRetry(delay);
    }
    void StartRetry(double delay) {
        retry.Interval=(int)Math.Max(1,Math.Min(Int32.MaxValue,Math.Ceiling(delay)));
        retry.Start();
    }
    internal void PackageFound(){retry.Stop();startupRecheck=false;failures=0;}
    public void Dispose() {if(disposed)return;disposed=true;retry.Dispose();timer.Dispose();}
}
}
