using SynapseFree.Core.Config;

namespace SynapseFree.Core.Input;

/// <summary>Plays macro steps through an injector. Anything still held when playback ends or is cancelled is released.</summary>
public static class MacroPlayer
{
    /// <summary>Minimum gap between iterations of a repeating macro with no delays of its own.</summary>
    public const int MinimumRepeatGapMs = 15;

    /// <summary>Plays the macro <paramref name="iterations"/> times (int.MaxValue = until cancelled).</summary>
    public static void Play(Macro macro, IInputInjector injector, int iterations, CancellationToken token)
    {
        var heldKeys = new List<int>();
        var heldButtons = new List<MouseButton>();
        bool hasDelays = macro.Steps.Any(s => s.Kind == MacroStepKind.Delay && s.DelayMs > 0);
        try
        {
            for (int i = 0; i < iterations && !token.IsCancellationRequested; i++)
            {
                if (i > 0 && !hasDelays && Wait(MinimumRepeatGapMs, token))
                    break;

                foreach (var step in macro.Steps)
                {
                    if (token.IsCancellationRequested)
                        return;
                    switch (step.Kind)
                    {
                        case MacroStepKind.KeyDown:
                            injector.KeyDown(step.Vk);
                            heldKeys.Add(step.Vk);
                            break;
                        case MacroStepKind.KeyUp:
                            injector.KeyUp(step.Vk);
                            heldKeys.Remove(step.Vk);
                            break;
                        case MacroStepKind.MouseDown:
                            injector.MouseDown(step.Button);
                            heldButtons.Add(step.Button);
                            break;
                        case MacroStepKind.MouseUp:
                            injector.MouseUp(step.Button);
                            heldButtons.Remove(step.Button);
                            break;
                        case MacroStepKind.Text when !string.IsNullOrEmpty(step.Text):
                            injector.TypeText(step.Text);
                            break;
                        case MacroStepKind.Delay when step.DelayMs > 0:
                            if (Wait(step.DelayMs, token))
                                return;
                            break;
                    }
                }
            }
        }
        finally
        {
            for (int i = heldKeys.Count - 1; i >= 0; i--)
                injector.KeyUp(heldKeys[i]);
            for (int i = heldButtons.Count - 1; i >= 0; i--)
                injector.MouseUp(heldButtons[i]);
        }
    }

    /// <summary>Returns true if cancelled during the wait.</summary>
    private static bool Wait(int milliseconds, CancellationToken token) => token.WaitHandle.WaitOne(milliseconds);
}
