using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MonoMod.Utils;
using MonoMod.RuntimeDetour;
using Monocle;
using TAS;
using TAS.Input;
using TAS.Utils;
using TAS.Input.Commands;
using StudioCommunication;

namespace Celeste.Mod.CelestePlaybackAdapter;

public class CelestePlaybackAdapterModule : EverestModule {

    #region Module Setup

    public static CelestePlaybackAdapterModule Instance { get; private set; } = null!;

    public override Type SettingsType => typeof(CelestePlaybackAdapterModuleSettings);

    public static CelestePlaybackAdapterModuleSettings Settings =>
        (CelestePlaybackAdapterModuleSettings)Instance._Settings;

    public override Type SessionType => typeof(CelestePlaybackAdapterModuleSession);
    public static CelestePlaybackAdapterModuleSession Session => (CelestePlaybackAdapterModuleSession)Instance._Session;

    public override Type SaveDataType => typeof(CelestePlaybackAdapterModuleSaveData);

    public static CelestePlaybackAdapterModuleSaveData SaveData =>
        (CelestePlaybackAdapterModuleSaveData)Instance._SaveData;

    public CelestePlaybackAdapterModule() {
        Instance = this;

#if DEBUG
        Logger.SetLogLevel(nameof(CelestePlaybackAdapterModule), LogLevel.Verbose);
#else
        Logger.SetLogLevel(nameof(CelestePlaybackAdapterModule), LogLevel.Info);
#endif
    }

    #endregion
    #region Input Generation
    
    /*
     * This is where your main logic happens.
     * You'll probably want to build stuff around this for a more complex setup, but this is the bare minimum.
     */

    /// This is a short TAS snippet, which will get executed before giving full control to the procedural input generation.
    private static readonly string[] Prolog = ["console load 1", "1", "89"];

    /// Speed factor at which the TAS is played. Increase value arbitrarily to go beyond realtime playback.
    private static float PlaybackSpeed => 2.0f;

    private struct Input() {
        /// Buttons which should be pressed.
        public Actions Actions = Actions.None;

        /// Analog stick inputs. Only used when the Actions.Feather flag is set.
        public Vector2Short Analog = new Vector2Short(0, 0);
        public Vector2Short DashOnlyAnalog = new Vector2Short(0, 0);

        /// Additional keyboard keys which should be pressed. Should only be used for modded binds.
        public HashSet<Keys> KeyboardKeys = [];
    }

    /// This function is resonsible for generating your dynamic inputs.
    /// It is invoked once per frame and should return the input for the next frame.
    private static Input NextFrame() {
        var input = new Input();

        if (Engine.Scene.Tracker.GetEntity<Player>() is not { } player) return input;

        input.Actions |= Actions.Right | Actions.Up | Actions.Grab;

        if (!player.OnGround()) {
            if (player.jumpGraceTimer > 0.0f || player.varJumpTimer > 0.0f) {
                input.Actions |= Actions.Jump;
            } else {
                input.Actions |= Actions.Dash;
            }
        }

        return input;
    }

    #endregion
    #region Playback Handling

    /*
     * Hijack CelesteTAS playback with hooks to perform our own logic.
     * This of course breaks regular TAS playback, but if we'd want that, this mod just shouldn't be loaded.
     */

    private static readonly PropertyInfo p_Manager_PlaybackSpeed = typeof(Manager).GetProperty(nameof(Manager.PlaybackSpeed), BindingFlags.Public | BindingFlags.Static)!;

    private Hook? hook_Manager_IsDraft;
    private Hook? hook_InputController_RefreshInputs;
    private Hook? hook_InputController_AdvanceFrame;

    private static int prologInputs;

    public override void Load() {
        hook_Manager_IsDraft = new Hook(typeof(Manager).GetMethod("IsDraft", BindingFlags.NonPublic | BindingFlags.Static)!, On_Manager_IsDraft);
        hook_InputController_RefreshInputs = new Hook(typeof(InputController).GetMethod(nameof(InputController.RefreshInputs))!, On_InputController_RefreshInputs);
        hook_InputController_AdvanceFrame = new Hook(typeof(InputController).GetMethod(nameof(InputController.AdvanceFrame))!, On_InputController_AdvanceFrame);
    }

    public override void Unload() {
        hook_Manager_IsDraft?.Dispose();
        hook_InputController_RefreshInputs?.Dispose();
        hook_InputController_AdvanceFrame?.Dispose();
    }

    private delegate bool orig_Manager_IsDraft();
    private static bool On_Manager_IsDraft(orig_Manager_IsDraft orig) {
        return false;
    }

    private delegate void orig_InputController_RefreshInputs(InputController self, bool forceRefresh);
    private static void On_InputController_RefreshInputs(orig_InputController_RefreshInputs orig, InputController self, bool forceRefresh) {
        // Forward playback speed
        p_Manager_PlaybackSpeed.SetValue(null, PlaybackSpeed);

        if (!self.NeedsReload && !forceRefresh) {
            // Fill stored inputs with padding values
            while (self.Inputs.Count <= self.CurrentFrameInTas) {
                self.AddFrames("100", "<internal>", 0, 0);
            }

            return;
        }

        self.Clear();

        // Read in prolog
        try {
            self.ReadLines(Prolog, "<internal>", 0, 0, 0, 0);
        } catch (Exception ex) {
            Logger.LogDetailed(ex, nameof(CelestePlaybackAdapterModule));
            self.Clear();
            return;
        }

        // Validate inputs
        if (Manager.NextState == Manager.State.Disabled) {
            self.Clear();
            Manager.DisableRunLater();
        } else {
            AttributeUtils.Invoke<ParseFileEndAttribute>();
            if (Manager.NextState == Manager.State.Disabled) {
                self.Clear();
                Manager.DisableRunLater();
            } else {
                self.NeedsReload = false;
            }
        }

        prologInputs = self.Inputs.Count;
        
        // Fill stored inputs with padding values
        while (self.Inputs.Count <= self.CurrentFrameInTas) {
            self.AddFrames("100", "<internal>", 0, 0);
        }
    }

    private delegate void orig_InputController_AdvanceFrame(InputController self, out bool couldPlayback);
    private static void On_InputController_AdvanceFrame(orig_InputController_AdvanceFrame orig, InputController self, out bool couldPlayback) {
        orig(self, out couldPlayback);
        if (self.CurrentFrameInTas <= prologInputs) return;

        // Actually inject the current input
        var input = NextFrame();

        // Setup controller state
        GamePadDPad pad;
        GamePadThumbSticks sticks;

        if (input.Actions.Has(Actions.Feather)) {
            pad = new GamePadDPad(ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            sticks = new GamePadThumbSticks(
                new Vector2(input.Analog.X / (float) short.MaxValue, input.Analog.Y / (float)short.MaxValue),
                new Vector2(input.DashOnlyAnalog.X / (float)short.MaxValue, input.DashOnlyAnalog.Y / (float)short.MaxValue));
        } else {
            pad = new GamePadDPad(
                input.Actions.Has(Actions.Up) ? ButtonState.Pressed : ButtonState.Released, 
                input.Actions.Has(Actions.Down) ? ButtonState.Pressed : ButtonState.Released, 
                input.Actions.Has(Actions.Left) ? ButtonState.Pressed : ButtonState.Released, 
                input.Actions.Has(Actions.Right) ? ButtonState.Pressed : ButtonState.Released);
            sticks = new GamePadThumbSticks(new Vector2(0.0f, 0.0f), new Vector2(input.DashOnlyAnalog.X / (float)short.MaxValue, input.DashOnlyAnalog.Y / (float)short.MaxValue));
        }

        var state = new GamePadState(
            sticks,
            new GamePadTriggers(input.Actions.Has(Actions.Journal) ? 1f : 0f, 0),
            new GamePadButtons(
                  (input.Actions.Has(Actions.Jump) ? BindingHelper.JumpAndConfirm : 0)
                | (input.Actions.Has(Actions.Jump2) ? BindingHelper.Jump2 : 0)
                | (input.Actions.Has(Actions.DemoDash) ? BindingHelper.DemoDash : 0)
                | (input.Actions.Has(Actions.DemoDash2) ? BindingHelper.DemoDash2 : 0)
                | (input.Actions.Has(Actions.Dash) ? BindingHelper.DashAndTalkAndCancel : 0)
                | (input.Actions.Has(Actions.Dash2) ? BindingHelper.Dash2AndCancel : 0)
                | (input.Actions.Has(Actions.Grab) ? BindingHelper.Grab : 0)
                | (input.Actions.Has(Actions.Grab2) ? BindingHelper.Grab2 : 0)
                | (input.Actions.Has(Actions.Start) ? BindingHelper.Pause : 0)
                | (input.Actions.Has(Actions.Restart) ? BindingHelper.QuickRestart : 0)
                | (input.Actions.Has(Actions.Up) ? BindingHelper.Up : 0)
                | (input.Actions.Has(Actions.Down) ? BindingHelper.Down : 0)
                | (input.Actions.Has(Actions.Left) ? BindingHelper.Left : 0)
                | (input.Actions.Has(Actions.Right) ? BindingHelper.Right : 0)
                | (input.Actions.Has(Actions.Journal) ? BindingHelper.JournalAndTalk : 0)
            ),
            pad
        );
    
        var gamePad = MInput.GamePads[global::Celeste.Input.Gamepad];
        gamePad.PreviousState = gamePad.CurrentState;
        gamePad.CurrentState = state;

        // Setup keyboard state
        MInput.Keyboard.PreviousState = MInput.Keyboard.CurrentState;

        var keys = PressCommand.GetKeys();
        if (input.Actions.Has(Actions.Confirm)) {
            keys.Add(BindingHelper.Confirm2);
        }
        if (input.Actions.Has(Actions.LeftMoveOnly)) {
            keys.Add(BindingHelper.LeftMoveOnly);
        }
        if (input.Actions.Has(Actions.RightMoveOnly)) {
            keys.Add(BindingHelper.RightMoveOnly);
        }
        if (input.Actions.Has(Actions.UpMoveOnly)) {
            keys.Add(BindingHelper.UpMoveOnly);
        }
        if (input.Actions.Has(Actions.DownMoveOnly)) {
            keys.Add(BindingHelper.DownMoveOnly);
        }
        keys.UnionWith(input.KeyboardKeys);

        MInput.Keyboard.CurrentState = new KeyboardState(keys.ToArray());

        // Update inputs
        MouseCommand.SetMouseState();
        MInput.UpdateVirtualInputs();
    }

    #endregion
}