using System.Collections;

namespace Engine.Core.Diagnostics;

public sealed class DiagnosticCollector : IDiagnosticSink
{
    private readonly List<Diagnostic> _diagnostics = new();
    private readonly IReadOnlyList<Diagnostic> _view;

    private readonly int _maxCount;
    private int _start;

    public DiagnosticCollector()
        : this(int.MaxValue)
    {
    }

    public DiagnosticCollector(int maxCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            maxCount);

        _maxCount = maxCount;
        _view = new DiagnosticView(this);
    }

    public int Count => _diagnostics.Count;

    public int MaxCount => _maxCount;

    public IReadOnlyList<Diagnostic> Diagnostics =>
        _view;

    public void Report(Diagnostic diagnostic)
    {
        if (_diagnostics.Count < _maxCount)
        {
            _diagnostics.Add(diagnostic);
            return;
        }

        _diagnostics[_start] = diagnostic;

        _start++;

        if (_start == _maxCount)
        {
            _start = 0;
        }
    }

    public void Clear()
    {
        _diagnostics.Clear();
        _start = 0;
    }

    private Diagnostic GetDiagnostic(int index)
    {
        if ((uint)index >= (uint)Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(index));
        }

        var physicalIndex =
            (int)(((long)_start + index) % Count);

        return _diagnostics[physicalIndex];
    }

    private sealed class DiagnosticView
        : IReadOnlyList<Diagnostic>
    {
        private readonly DiagnosticCollector _owner;

        public DiagnosticView(
            DiagnosticCollector owner)
        {
            _owner = owner;
        }

        public int Count => _owner.Count;

        public Diagnostic this[int index] =>
            _owner.GetDiagnostic(index);

        public IEnumerator<Diagnostic> GetEnumerator()
        {
            for (var i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}