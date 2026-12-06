using System;
using Epic.OnlineServices;
using Epic.OnlineServices.Platform;

namespace GoNuts.Accounts {
    internal static class EpicNativeCheck {
        internal static int Main(){
            var init=EpicAccount.SdkOptions();
            Result boot=PlatformInterface.Initialize(ref init);
            Console.WriteLine("EOS_Initialize = "+boot);
            if(boot!=Result.Success)return 1;
            Result stop=PlatformInterface.Shutdown();
            Console.WriteLine("EOS_Shutdown = "+stop);
            return stop==Result.Success?0:1;
        }
    }
}
