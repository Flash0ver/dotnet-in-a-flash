# Boxing and Unboxing

> [!NOTE]
> This post is part of the [2026 C# Advent calendar](https://csadvent.christmas): two C# posts a day, December 1–25.

## Index

## Remarks

As I am not all to familiar with international holidays in general, I am unfamiliar with the Boxing Day in particular. So I am about to commit a off-by-one error by publishing this blog post about Boxing one day early on `2026-12-25`.

## Boxing

When converting a value type (`struct`) to either an `object` or an `interface` that the type implements, implicitly or explicit, it is boxed onto the managed heap. Each boxed value is a separate `System.Object`.

```CSharp
int number = 2026;
object @implicit = number;
var @explicit = (object)number;

Console.WriteLine($"ReferenceEquals: {@implicit == @explicit}"); // ReferenceEquals: False
```

```CSharp
DateTimeOffset date = new(new DateOnly(2026, 12, 25), new TimeOnly(06, 00), TimeSpan.FromHours(1));
IFormattable @implicit = date;
var @explicit = (IFormattable)date;

Console.WriteLine($"Implicit: {@implicit.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture)}"); // Implicit: 2026-12-25 06:00:00.0000000
Console.WriteLine($"Explicit: {@explicit.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture)}"); // Explicit: 2026-12-25 06:00:00.0000000
```

Boxing is not for free, as a new object is instantiated on the heap.

In order to avoid boxing allocations, generic types and members can be used, such as `List<T>`, `Span<T>`, and LINQ extension methods.

Let's take `ImmutableArray<T>` as an example. `ImmutableArray<T>` is a thin wrapper over an _SZ Array_, implemented as a `struct`, with none of its members allowing mutation. `ImmutableArray<T>` also implements the `IEnumerable<T>` interface, rendering it eligible for all of the `System.Linq.Enumerable` extension methods. Since this would incur an implicit boxing operation, there are also `System.Linq.ImmutableArrayExtensions` that accept an `ImmutableArray<T>` in order to avoid boxing, like `Select` and `Where`. But there is no such an overload for `Sum`, so the compiler binds to a method of the `IEnumerable<T>` variant that causes a boxing allocation at runtime.

The last benchmark shows an alternative using `AsSpan`. Typically, conversion methods prefixed with `As` are allocation-free, where conversion methods starting with `To` (e.g. `ToString`) do case heap allocations.

Consider this `ILogger` Extension Method: `Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(this ILogger logger, string? message, params object?[] args)`.
Passing `args` to format the message template will not only allocate an `object`-Array, but also box each value type passed.
This is why high-performance logging and compile-time logging source generation were introduced.

Source-generated logging utilizes `LoggerMessage.Define` and performs an `ILogger.IsEnabled(LogLevel)`-check for best performance.

As a final example for boxing, I want to highlight `System.Diagnostics.TagList`. The `TagList` is a collection of `KeyValuePair<string, object?>` that is optimized for memory allocations by storing up to eight tags on the stack.

When implementing the `TagList`, a mistake was made that cannot be fixed without a binary-breaking change: The implicit interface implementation of `IEnumerable<T>.GetEnumerator()` does not return the `struct`-based `TagList.Enumerator`, but an `IEnumerator<KeyValuePair<string, object?>>`. In contrast, `System.Collections.Generic.List<T>` has an implementation of `GetEnumerator()` that returns the nested `List<T>.Enumerator`, alongside the generic and non-generic explicit interface implementations inherited from `IEnumerable<T>`.

```CSharp
namespace System.Collections.Generic
{
  public class List<T> : IEnumerable<T>, IEnumerable
  {
    public Enumerator GetEnumerator() => new Enumerator(this);

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<T>)this).GetEnumerator();

    public struct Enumerator : IEnumerator<T>, IEnumerator
    {
      internal Enumerator(List<T> list);

      public T Current { get; }
      object? IEnumerator.Current { get; }

      public bool MoveNext();
      void IEnumerator.Reset();
      public void Dispose();
    }
  }
}
```

```CSharp
public struct TagList : IEnumerable<KeyValuePair<string, object?>>, IEnumerable
{
  public readonly IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => new Enumerator(in this);

  readonly IEnumerator IEnumerable.GetEnumerator() => new Enumerator(in this);

  public struct Enumerator : IEnumerator<KeyValuePair<string, object?>>, IEnumerator
  {
    internal Enumerator(in TagList tagList);

    public KeyValuePair<string, object?> Current { get; }
    object IEnumerator.Current { get; }

    public bool MoveNext();
    public void Reset();
    public void Dispose();
  }
}
```

This performance patterns allows the compiler to lower a `foreach` statement to use the stack-allocated `List<T>.Enumerator`. But without returning the nested `struct`-Enumerator in the method signature, yet instantiating it in the method implementation, an implicit boxing allocation occurs.

```CSharp
public static void Enumerate(List<KeyValuePair<string, object?>> list)
{
  foreach (KeyValuePair<string, object?> element in list)
  {
    _ = element;
  }
}

[CompilerGenerated]
public static void Lowered(List<KeyValuePair<string, object?>> list)
{
  List<KeyValuePair<string, object>>.Enumerator enumerator = list.GetEnumerator();
  try
  {
    while (enumerator.MoveNext())
    {
      KeyValuePair<string, object> element = enumerator.Current;
    }
  }
  finally
  {
    enumerator.Dispose();
  }
}
```

```CSharp
public static void Enumerate(TagList tags)
{
  foreach (KeyValuePair<string, object?> tag in tags)
  {
    _ = tag;
  }
}

[CompilerGenerated]
public static void Enumerate(TagList tags)
{
  IEnumerator<KeyValuePair<string, object>> enumerator = tags.GetEnumerator();
  try
  {
    while (enumerator.MoveNext())
    {
      KeyValuePair<string, object> tag = enumerator.Current;
    }
  }
  finally
  {
    if (enumerator != null)
      enumerator.Dispose();
  }
}
```

But not to worry ... .NET 10 to the rescue.
The JIT can now apply _devirtualization_ (and possibly _inlining_) in order to "see through" the signature and see the actual `struct`-based Enumerator type.

There is so much more that can be discussed about `TagList`. But this is a post for another time.

## Unboxing

Unboxing is the inverse operation of converting the value type out of the `object`.
Unboxing is always explicit as it may fail with an `InvalidCastException`.

```CSharp
object boxed = 2026;
var number = (int)boxed;

Console.WriteLine($"Unboxed: {number}"); // Unboxed: 2026
_ = (float)boxed; // System.InvalidCastException: Unable to cast object of type 'System.Int32' to type 'System.Single'.
```

```CSharp
IFormattable boxed = new DateTimeOffset(new DateOnly(2026, 12, 25), new TimeOnly(06, 00), TimeSpan.FromHours(1));
var date = (DateTimeOffset)boxed;

Console.WriteLine($"Unboxed: {date.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture)}"); // Unboxed: 2026-12-25 06:00:00.0000000
_ = (DateTime)boxed; // System.InvalidCastException: Unable to cast object of type 'System.DateTimeOffset' to type 'System.DateTime'.
```

Unboxing is not for free either. Although no additional heap allocations are caused, still a rather heavy type cast is performed.

## Summary

So much for my thoughts on Boxing and Unboxing.
Thank you very much for reading this blog post.
