namespace Hearbud
{
    /// <summary>
    /// One row in a device dropdown: the endpoint friendly name plus whether
    /// it is the starred (favorite) source for its side. Rendered with a
    /// "★ " marker via the XAML item template (<see cref="ToString"/> keeps
    /// the marker for any untemplated display, e.g. accessibility text).
    /// </summary>
    public sealed class DeviceChoice
    {
        public DeviceChoice(string name, bool isFavorite)
        {
            Name = name;
            IsFavorite = isFavorite;
        }

        public string Name { get; }
        public bool IsFavorite { get; }

        public override string ToString() => IsFavorite ? "★ " + Name : Name;
    }
}
