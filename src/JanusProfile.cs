using System;
using System.IO;

namespace BrainResearchDock
{
    internal static class JanusProfile
    {
        internal const string PresetMutexName = @"Local\JANUS.Prompts.FillingPresets.v1";
        internal const string WorkflowRootVariable = "JANUS_PROMPTS_WORKFLOW_ROOT";
        internal static string DataDirectory
        {
            get
            {
                string custom = Environment.GetEnvironmentVariable("JANUS_PROMPTS_DATA_DIR");
                return string.IsNullOrWhiteSpace(custom) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JANUS", "Prompts") : Path.GetFullPath(custom);
            }
        }
    }
}
