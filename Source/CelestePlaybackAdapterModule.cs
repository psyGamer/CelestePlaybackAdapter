using System;

namespace Celeste.Mod.CelestePlaybackAdapter;

public class CelestePlaybackAdapterModule : EverestModule {
    public static CelestePlaybackAdapterModule Instance { get; private set; }

    public override Type SettingsType => typeof(CelestePlaybackAdapterModuleSettings);
    public static CelestePlaybackAdapterModuleSettings Settings => (CelestePlaybackAdapterModuleSettings) Instance._Settings;

    public override Type SessionType => typeof(CelestePlaybackAdapterModuleSession);
    public static CelestePlaybackAdapterModuleSession Session => (CelestePlaybackAdapterModuleSession) Instance._Session;

    public override Type SaveDataType => typeof(CelestePlaybackAdapterModuleSaveData);
    public static CelestePlaybackAdapterModuleSaveData SaveData => (CelestePlaybackAdapterModuleSaveData) Instance._SaveData;

    public CelestePlaybackAdapterModule() {
        Instance = this;
#if DEBUG
        // debug builds use verbose logging
        Logger.SetLogLevel(nameof(CelestePlaybackAdapterModule), LogLevel.Verbose);
#else
        // release builds use info logging to reduce spam in log files
        Logger.SetLogLevel(nameof(CelestePlaybackAdapterModule), LogLevel.Info);
#endif
    }

    public override void Load() {
        // TODO: apply any hooks that should always be active
    }

    public override void Unload() {
        // TODO: unapply any hooks applied in Load()
    }
}