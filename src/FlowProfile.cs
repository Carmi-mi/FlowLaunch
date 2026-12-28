using System;
using System.IO;
using System.Threading;
namespace FlowLaunch {
 internal static class FlowProfile {
  internal const string PresetMutexName=@"Local\FlowLaunch.Prompts.FillingPresets.v1";
  internal const string WorkflowRootVariable="FLOWLAUNCH_PROMPTS_WORKFLOW_ROOT";
  internal static string DataDirectory {
   get {
    string custom=Environment.GetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR");
    if(string.IsNullOrWhiteSpace(custom))custom=Environment.GetEnvironmentVariable("JANUS_PROMPTS_DATA_DIR");
    return string.IsNullOrWhiteSpace(custom)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FlowLaunch","Prompts"):Path.GetFullPath(custom);
   }
  }
  internal static void PrepareProfile() {
   if(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR")) || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("JANUS_PROMPTS_DATA_DIR")))return;
   string legacy=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JANUS","Prompts");
   MigrateLegacy(legacy,DataDirectory);
  }
  internal static void MigrateLegacy(string legacy,string target) {
   using(var mutex=new Mutex(false,@"Local\FlowLaunch.Prompts.Migration.v1")) {
    bool held=false;
    try {
     try{held=mutex.WaitOne(5000);}catch(AbandonedMutexException){held=true;}
     if(!held)throw new IOException("旧版数据正在迁移，请稍后重试。");
     if(Directory.Exists(target) || !Directory.Exists(legacy))return;
     string staging=target+".migrate-"+Guid.NewGuid().ToString("N");
     Directory.CreateDirectory(Path.GetDirectoryName(target));Directory.CreateDirectory(staging);
     try {
      foreach(string name in new[]{"workflows.json","filling-presets.json","clientProfiles.json","position.txt"}) {
       string source=Path.Combine(legacy,name);if(File.Exists(source))File.Copy(source,Path.Combine(staging,name));
      }
      Directory.Move(staging,target);
     }finally{if(Directory.Exists(staging) && Path.GetFullPath(staging).StartsWith(Path.GetFullPath(target)+".migrate-",StringComparison.OrdinalIgnoreCase)){foreach(string file in Directory.GetFiles(staging))File.Delete(file);Directory.Delete(staging);}}
    }finally{if(held)mutex.ReleaseMutex();}
   }
  }
 }
}
