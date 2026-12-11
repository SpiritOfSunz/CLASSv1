namespace ClassV1.Input;

internal enum PrimaryButton { Idle, Down, Held, Up }

internal sealed class PrimaryHold
{
    internal bool Active { get; private set; }

    internal PrimaryButton Sample(bool pressed, bool held, bool allowed)
    {
        if (Active)
        {
            if (allowed && held) return PrimaryButton.Held;
            Active = false;
            return PrimaryButton.Up;
        }
        if (!allowed || !pressed) return PrimaryButton.Idle;
        Active = true;
        return PrimaryButton.Down;
    }

    internal void Reset() => Active = false;
}
