using System;
using System.Runtime.InteropServices;
using System.Threading;
namespace MouseDz {
static class ClipboardAccess {
    internal static bool Try(Action action,Func<bool> active,Action<int> wait=null) {
        for(int attempt=0;attempt<6&&active();attempt++){
            try {action();return true;}
            catch(ExternalException){if(attempt==5)return false;(wait??Thread.Sleep)(80);}
        }
        return false;
    }
}
}