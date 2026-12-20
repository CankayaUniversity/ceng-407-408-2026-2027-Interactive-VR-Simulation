namespace WorkplaceStudio.Core
{
    // The six two-line titles shown on the home screen, advancing one step per start.
    public static class HomeLines
    {
        public static readonly string[] All =
        {
            "Glide into\nyour craft.",
            "Your field,\nyour pace.",
            "Learn it\nby walking.",
            "Make it\nlook easy.",
            "Step in.\nFlow on.",
            "Walk it first.\nThen do it.",
        };

        public static int Next(int saved)
        {
            int index = saved >= 0 && saved < All.Length ? saved : All.Length - 1;
            return (index + 1) % All.Length;
        }
    }
}
