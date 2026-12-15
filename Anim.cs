using System;
using System.Collections.Generic;

namespace EndlessDesktop;

/// Функции плавности для анимаций.
public static class Ease
{
    public static float Clamp01(float t) => t < 0f ? 0f : (t > 1f ? 1f : t);
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;

    public static float OutCubic(float t) { float u = 1f - Clamp01(t); return 1f - u * u * u; }
    public static float OutQuint(float t) { float u = 1f - Clamp01(t); return 1f - u * u * u * u * u; }

    public static float InOutCubic(float t)
    {
        t = Clamp01(t);
        return t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3f) / 2f;
    }

    /// Мягкий «перелёт» в конце — для появления окон и виджетов.
    public static float OutBack(float t)
    {
        t = Clamp01(t);
        const float c1 = 1.4f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }
}

/// Плавные «наведения»: для каждого объекта хранится значение 0..1, которое догоняет цель.
/// Значение не зависит от частоты кадров (экспоненциальное сглаживание по времени).
internal sealed class AnimTable
{
    private readonly Dictionary<object, float> _values = new();
    private readonly List<object> _scratch = new();

    /// true, если в этом кадре хоть одно значение ещё не дошло до цели — нужен следующий кадр.
    public bool Busy { get; private set; }

    public void BeginFrame() => Busy = false;

    /// Сообщить, что анимация ещё идёт (например, появление окна).
    public void Keep() => Busy = true;

    public float Step(object key, bool on, float dt, float speed = 14f)
    {
        _values.TryGetValue(key, out float cur);
        float target = on ? 1f : 0f;
        if (Math.Abs(cur - target) < 0.003f) cur = target;
        else
        {
            cur += (target - cur) * (1f - MathF.Exp(-speed * dt));
            Busy = true;
        }
        _values[key] = cur;
        return cur;
    }

    public float Peek(object key) => _values.TryGetValue(key, out float v) ? v : 0f;

    /// Удаляет значения объектов, которых уже нет.
    public void Prune(Func<object, bool> isAlive)
    {
        _scratch.Clear();
        foreach (var k in _values.Keys) if (!isAlive(k)) _scratch.Add(k);
        foreach (var k in _scratch) _values.Remove(k);
    }
}
