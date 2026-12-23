using System;
using System.Windows.Forms;
namespace MouseDz {
sealed class UpdatePolling : IDisposable {
    internal const int IntervalMilliseconds=15*60*1000;
    readonly Timer timer;
    readonly Action check;
    bool started,disposed;
    public UpdatePolling(Action check,int interval=IntervalMilliseconds) {
        this.check=check;
        timer=new Timer{Interval=interval};
        timer.Tick+=(s,e)=>{if(!disposed)check();};
    }
    public void Start() {
        if(started||disposed)return;
        started=true;timer.Start();check();
    }
    public void Dispose() {if(disposed)return;disposed=true;timer.Dispose();}
}
}