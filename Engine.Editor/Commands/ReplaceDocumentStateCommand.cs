namespace Engine.Editor.Commands;

internal sealed class ReplaceDocumentStateCommand<T> : IEditorCommand
{
    private readonly T _before;
    private readonly T _after;
    private readonly Func<T, T> _clone;
    private readonly Action<T> _apply;

    public ReplaceDocumentStateCommand(
        T before,
        T after,
        Func<T, T> clone,
        Action<T> apply)
    {
        ArgumentNullException.ThrowIfNull(clone);
        ArgumentNullException.ThrowIfNull(apply);

        _clone = clone;
        _apply = apply;

        _before = clone(before);
        _after = clone(after);
    }

    public void Execute()
    {
        _apply(_clone(_after));
    }

    public void Undo()
    {
        _apply(_clone(_before));
    }
}