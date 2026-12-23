using System;
using System.Threading;
namespace MouseDz {
// Fixed storage avoids per-event allocations while preserving every input in order.
sealed class PacketQueue {
    readonly Packet[] packets;
    readonly object gate=new object();
    int head,count;
    bool closed;
    public PacketQueue(int capacity=256){if(capacity<1)throw new ArgumentOutOfRangeException("capacity");packets=new Packet[capacity];}
    public bool Add(Packet p){lock(gate){
        if(closed)return false;
        // Return releases remote keys/buttons and replaces stale queued input.
        if(p.Type==6){head=0;count=0;}
        if(count==packets.Length)return false;
        packets[(head+count)%packets.Length]=p;
        if(count++==0)Monitor.Pulse(gate);
        return true;
    }}
    public bool Take(out Packet p,int timeout){lock(gate){
        if(count==0&&!closed&&timeout>0)Monitor.Wait(gate,timeout);
        if(count==0){p=default(Packet);return false;}
        p=packets[head];head=(head+1)%packets.Length;count--;return true;
    }}
    public void Close(){lock(gate){closed=true;head=count=0;Monitor.PulseAll(gate);}}
}
}