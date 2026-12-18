namespace WorkplaceStudio.Desktop
{
    // A scene-independent part of the studio (runner, Piko, library, picker, editor). The session attaches every
    // component to each scene it opens and detaches it when the scene goes.
    public interface ISceneComponent
    {
        void Attach(SceneContext context);
        void Detach();
    }
}
