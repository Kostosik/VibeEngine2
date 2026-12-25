namespace Engine.Input;

public sealed class ActionInput : IPhasedInput
{
    private readonly IInputBackend _backend;
    private readonly InputActionMap _actionMap;
    private readonly Predicate<InputBinding> _isInactiveBinding;
    private readonly Dictionary<InputAction, float> _currentValues = new();
    private readonly Dictionary<InputAction, float> _previousValues = new();
    private readonly HashSet<InputBinding>
    _suppressedBindings = new();

    private readonly HashSet<InputBinding>
        _activeBindings = new();
    public ActionInput(
        IInputBackend backend,
        InputActionMap actionMap)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(actionMap);

        _backend = backend;
        _actionMap = actionMap;
        _isInactiveBinding = IsInactiveBinding;
    }

    public void Update()
    {
        UpdateBackend();

        UpdateActions();
    }

    public void UpdateBackend()
    {
        _backend.Update();
    }

    public void UpdateActions(
        InputDeviceCategory consumedDevices =
            InputDeviceCategory.None)
    {
        _previousValues.Clear();

        foreach (var pair in _currentValues)
        {
            _previousValues[pair.Key] = pair.Value;
        }

        _currentValues.Clear();
        if (consumedDevices == InputDeviceCategory.None &&
    _suppressedBindings.Count == 0)
        {
            foreach (var action in _actionMap.Actions)
            {
                _currentValues[action] =
                    _actionMap.GetValue(action, _backend);
            }

            return;
        }
        _activeBindings.Clear();

        foreach (var action in _actionMap.Actions)
        {
            var value = 0.0f;
            var bindings = _actionMap.GetBindings(action);

            for (var i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];

                _activeBindings.Add(binding.Binding);

                var bindingValue = EvaluateBinding(
                    binding,
                    consumedDevices);

                if (MathF.Abs(bindingValue) >
                    MathF.Abs(value))
                {
                    value = bindingValue;
                }
            }

            _currentValues[action] = value;
        }
        if (_suppressedBindings.Count > 0)
        {
            _suppressedBindings.RemoveWhere(
                _isInactiveBinding);
        }
    }

    private bool IsInactiveBinding(
    InputBinding binding)
    {
        return !_activeBindings.Contains(binding);
    }

    private float EvaluateBinding(
    InputActionMap.BindingEntry entry,
    InputDeviceCategory consumedDevices)
    {
        var binding = entry.Binding;
        var value = _backend.GetValue(binding);

        var consumed =
            (consumedDevices & entry.DeviceCategory) != 0;

        if (entry.IsTransient)
        {
            return consumed ? 0.0f : value;
        }

        if (value == 0.0f)
        {
            _suppressedBindings.Remove(binding);

            return 0.0f;
        }

        if (consumed)
        {
            _suppressedBindings.Add(binding);

            return 0.0f;
        }

        if (_suppressedBindings.Contains(binding))
        {
            return 0.0f;
        }

        return value;
    }

    public bool IsDown(
        InputAction action)
    {
        return GetCurrentValue(action) != 0.0f;
    }

    public bool IsPressed(
        InputAction action)
    {
        var current =
            GetCurrentValue(action);

        var previous =
            GetPreviousValue(action);

        return current != 0.0f &&
               previous == 0.0f;
    }

    public bool IsReleased(
        InputAction action)
    {
        var current =
            GetCurrentValue(action);

        var previous =
            GetPreviousValue(action);

        return current == 0.0f &&
               previous != 0.0f;
    }

    public float GetValue(
        InputAction action)
    {
        return GetCurrentValue(action);
    }

    private float GetCurrentValue(
        InputAction action)
    {
        return _currentValues.TryGetValue(
                action,
                out var value)
            ? value
            : 0.0f;
    }

    private float GetPreviousValue(
        InputAction action)
    {
        return _previousValues.TryGetValue(
                action,
                out var value)
            ? value
            : 0.0f;
    }
}