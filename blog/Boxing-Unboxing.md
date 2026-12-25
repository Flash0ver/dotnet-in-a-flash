# Boxing and Unboxing

> [!NOTE]
> This post is part of the [2026 C# Advent calendar][csharp-advent]: two C# posts a day, December 1–25.

## Index
- [Remarks](#remarks)
- [Boxing](#boxing)
  - [Example: ImmutableArray](#example-immutablearray)
  - [Example: Logging](#example-logging)
  - [Example: TagList](#example-taglist)
- [Unboxing](#unboxing)
  - [Example: Unsafe](#example-unsafe)
- [Summary](#summary)
- [Would you like to know more?](#would-you-like-to-know-more)
- [Metadata](#metadata)

## Remarks

As I am not all too familiar with international holidays in general, I am unfamiliar with Boxing Day in particular. So I am about to commit an off-by-one error by publishing this blog post about _Boxing_ (and _Unboxing_) one day early on `2026-12-25`.

## Boxing

When converting a value type (`struct`) to either an `object` or an `interface` that the type implements, implicitly or explicitly, the value is boxed onto the managed heap. Each boxed value is a separate `System.Object`.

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

For members receiving `object`, you can essentially pass any reference type (`class`) and any value type (`struct`). Not a `ref struct` though, like `Span<T>` and `ReadOnlySpan<T>`, as such types cannot be boxed because they must only live on the stack.

```CSharp
DateOnly date = new(2026, 12, 25);
TimeOnly time = new(06, 00, 00);
string text = String.Format(CultureInfo.InvariantCulture, "Date: {0}, Time: {1}", date, time);
Console.WriteLine(text); // Date: 12/25/2026, Time: 06:00
```

However, although powerful, _boxing_ conversions are not for free, as a new independent object is instantiated on the heap:

```CSharp
int value = 1;
object box = value;
value = 2;

Console.WriteLine($"Value: {value}"); // Value: 2
Console.WriteLine($"Box: {box}"); // Box: 1
```

Let's deliver some proof via `BenchmarkDotNet`.
For both runtime duration and heap memory allocated.

> [!NOTE]
> `BenchmarkDotNet` is a framework for authoring and executing micro-benchmarks.
> You can think of them as unit tests for performance.

```CSharp
private int _number;

[GlobalSetup]
public void Setup() => _number = 2026;

[Benchmark]
public object Boxing_Int32_To_Object() => _number;

[Benchmark]
public IFormattable Boxing_Int32_To_Interface() => _number;
```

```markdown
| Method                        | Mean      | Allocated |
|------------------------------ |----------:|----------:|
| Boxing_Int32_To_Object        |  6.038 ns |      24 B |
| Boxing_Int32_To_Interface     |  5.480 ns |      24 B |
```

In order to avoid these _boxing_ allocations, generic types and members can be used, such as `List<T>`, `Span<T>`, and LINQ extension methods.

### Example: ImmutableArray

Let's take `ImmutableArray<T>` as an example. `ImmutableArray<T>` is a thin wrapper over an _SZ Array_, implemented as a `struct`, with none of its members allowing mutation
`ImmutableArray<T>` also implements the `IEnumerable<T>` interface, rendering it eligible for all the `System.Linq.Enumerable` extension methods. Since these invocations would incur an implicit _boxing_ operation to `IEnumerable<T>`, there are also `System.Linq.ImmutableArrayExtensions` that accept an `ImmutableArray<T>` in order to avoid _boxing_, like `Select` and `Where`. However, there is currently no such overload for `Sum`, hence the compiler binds to a method of the `IEnumerable<T>` variant that causes a _boxing_ allocation at runtime.

```CSharp
private ImmutableArray<int> _array;
private IEnumerable<int> _enumerable = null!;

[GlobalSetup]
public void Setup()
{
    _array = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
    _enumerable = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
}

[Benchmark]
public int Sum_Enumerable() => _enumerable.Sum(); // int System.Linq.Enumerable.Sum(this IEnumerable<int> source)

[Benchmark]
public int Sum_ImmutableArray() => _array.Sum(); // int System.Linq.Enumerable.Sum(this IEnumerable<int> source)

[Benchmark]
public int Sum_Span()
{
    ReadOnlySpan<int> span = _array.AsSpan();
    return TensorPrimitives.Sum(span); // T System.Numerics.Tensors.TensorPrimitives.Sum<T>(ReadOnlySpan<T> x) where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>
}
```

The last benchmark shows an alternative using `AsSpan`. Typically, conversion methods prefixed with `As` are allocation-free, whereas conversion methods starting with `To` (e.g. `ToString`) may cause heap allocations.

Additionally, the last benchmark also shows the use of "Generic Math". Generic math was introduced in **.NET 7** (previewed in **.NET 6**) that comprises a set of generic interfaces that enable writing generic algorithms.
For example, members on `System.Math` are mostly of type `double`, requiring a separate `System.MathF` for `float`-based arithmetic. Also the `System.Linq.Enumerable.Sum` extension method has five overloads (`int`, `long`, `float`, `double`, `decimal`).
Now, with generic math, you can write a single Sum-Method that works with every numeric type satisfying the required generic interfaces. Well, at least you do not need to overload by numeric type anymore, but perhaps by generic collection type (e.g. `T[], IEnumerable<T>`, `ReadOnlySpan<T>`) in order to combine broad support and great performance.

### Example: Logging

Consider this `ILogger` Extension Method: `Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(this ILogger logger, string? message, params object?[] args)`.
Passing `args` to format the message template will not only allocate an `object`-Array but will also box each instance of a value type passed.
This is why high-performance logging and compile-time logging source generation were introduced:

```CSharp
private ILogger<LoggingBenchmarks> _logger = null!;
private DateOnly _date;

[GlobalSetup]
public void Setup()
{
    _logger = NullLogger<LoggingBenchmarks>.Instance;
    _date = new DateOnly(2026, 12, 25);
}

[Benchmark]
public void Logger_Extensions() => _logger.LogInformation("Year: {Year} - Month: {Month} - Day: {Day}", _date.Year, _date.Month, _date.Day);

[Benchmark]
public void Log_Method() => LogDate(_date.Year, _date.Month, _date.Day);

[LoggerMessage(LogLevel.Information, "Year: {Year} - Month: {Month} - Day: {Day}")]
private partial void LogDate(int year, int month, int day);
```

```markdown
| Method            | Mean      | Allocated |
|------------------ |----------:|----------:|
| Logger_Extensions | 59.085 ns |     120 B |
| Log_Method        |  5.561 ns |         - |
```

The _120 bytes_ allocated stem from the implicitly created `params`-`object`-Array, comprising an `object[3]` (_48 bytes_) plus 3 x _boxing_ of `int` (_24 B_ each).

Source-generated logging utilizes `LoggerMessage.Define` and performs an `ILogger.IsEnabled(LogLevel)`-check to achieve the best performance.

### Example: TagList

As a final example for _boxing_, I want to highlight `System.Diagnostics.TagList`. The `TagList` is a collection of `KeyValuePair<string, object?>` that is optimized for memory allocations by storing up to eight tags on the stack and instead creating a backing store on the heap for 9 or more tags.

When implementing the `TagList`, a mistake was made that cannot be fixed without a binary-breaking change:
The implicit interface implementation of `IEnumerable<T>.GetEnumerator()` does not return the `struct`-based `TagList.Enumerator`, but an `IEnumerator<KeyValuePair<string, object?>>`. In contrast, `System.Collections.Generic.List<T>` has an implementation of `GetEnumerator()` that returns the nested `List<T>.Enumerator` value type, alongside the generic and non-generic explicit interface implementations inherited from `IEnumerable<T>`.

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
namespace System.Diagnostics
{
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
}
```

This performance patterns (see `List<T>`) allows the compiler to lower a `foreach` statement to use the stack-allocated `List<T>.Enumerator`. But without returning the nested `struct`-Enumerator in the method signature, yet instantiating it in the method implementation (see `TagList`), an implicit _boxing_ allocation occurs.

```CSharp
public static void Enumerate(List<KeyValuePair<string, object?>> list)
{
  foreach (KeyValuePair<string, object?> element in list)
  {
    _ = element;
  }
}

// ... is lowered to:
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
public static void Enumerate(in TagList tags)
{
  foreach (KeyValuePair<string, object?> tag in tags)
  {
    _ = tag;
  }
}

// ... is lowered to:
[CompilerGenerated]
public static void Enumerate(in TagList tags)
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

Note the use of `List<T>.Enumerator` for the `List<T>`, and the use of `IEnumerator<T>` for the `TagList`.

Also note that passing the `TagList` "by-ref" avoids a copy-by-value of this larger `struct` that holds eight `KeyValuePair<string, object?>` instances on the stack.

Iterating through a `TagList` via a `foreach` statement boxes this large `struct` by converting the instantiated `TagList.Enumerator` to an `IEnumerator<T>`.
But not to worry ... **.NET 10** to the rescue:
The JIT can now apply _devirtualization_ (and possibly _inlining_) - powered by _Dynamic PGO_ (_profile-guided optimization_) - in order to "see through" the signature and see the actual `struct`-based Enumerator type.

```CSharp
private List<KeyValuePair<string, object?>> _list = null!;
private TagList _tags;

[GlobalSetup]
public void Setup()
{
    _list =
    [
        new KeyValuePair<string, object?>("key.one", "value-1"),
        new KeyValuePair<string, object?>("key.two", "value-2"),
    ];
    _tags = new TagList
    {
        { "key.one", "value-1" },
        { "key.two", "value-2" },
    };
}

[Benchmark]
public KeyValuePair<string, object?> Iterate_List_Enumerator()
{
    KeyValuePair<string, object?> last = default;

    foreach (KeyValuePair<string, object?> tag in _list)
    {
        last = tag;
    }

    return last;
}

[Benchmark]
public KeyValuePair<string, object?> Iterate_TagList_Enumerator()
{
    KeyValuePair<string, object?> last = default;

    foreach (KeyValuePair<string, object?> tag in _tags)
    {
        last = tag;
    }

    return last;
}
```

```markdown
| Method                     | Runtime   | Mean      | Allocated |
|--------------------------- |---------- |----------:|----------:|
| Iterate_List_Enumerator    | .NET 9.0  |  7.456 ns |         - |
| Iterate_List_Enumerator    | .NET 10.0 |  4.606 ns |         - |
|                            |           |           |           |
| Iterate_TagList_Enumerator | .NET 9.0  | 51.086 ns |     168 B |
| Iterate_TagList_Enumerator | .NET 10.0 | 31.345 ns |         - |
```

There is so much more that can be discussed about `TagList`. But this is a post for another time.

## Unboxing

_Unboxing_ is the inverse operation of converting the value type back from `object` - or an implemented `interface` - and possibly putting the value on the stack.
_Unboxing_ is always explicit, as it may fail with an `NullReferenceException` or an `InvalidCastException`.

```CSharp
object boxed = 2026;
var number = (int)boxed;

Console.WriteLine($"Unboxed: {number}"); // Unboxed: 2026
_ = (float)boxed; // System.InvalidCastException: Unable to cast object of type 'System.Int32' to type 'System.Single'.

boxed = null!;
_ = (int)boxed; // System.NullReferenceException: Object reference not set to an instance of an object.
```

```CSharp
IFormattable boxed = new DateTimeOffset(new DateOnly(2026, 12, 25), new TimeOnly(06, 00), TimeSpan.FromHours(1));
var date = (DateTimeOffset)boxed;

Console.WriteLine($"Unboxed: {date.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture)}"); // Unboxed: 2026-12-25 06:00:00.0000000
_ = (DateTime)boxed; // System.InvalidCastException: Unable to cast object of type 'System.DateTimeOffset' to type 'System.DateTime'.
```

With a defensive type cast, a potential `InvalidCastException` can be avoided:

```CSharp
object boxed = 2026;

if (boxed is float single)
{
    Console.WriteLine($"Single: {single}");
}
else if (boxed is int int32)
{
    Console.WriteLine($"Int32: {int32}"); // Int32: 2026
}
```

Just like _Boxing_, _Unboxing_ is not for free either. Although no additional heap allocations are caused, a rather heavy type cast is still performed.

### Example: Unsafe

Is any blog post by me complete without entering the danger zone? Hmm ... this should make me think ... anyway.
In cases where a member receving an `object` is invoked many times with different values of the same value type, you might consider using `System.Runtime.CompilerServices.Unsafe.Unbox<T>(object)` for a hot path.
With `Unsafe.Unbox<T>(object)` you receive a _mutable ref_ to a boxed value, so you can reuse the same box multiple times.

```CSharp
object box = new PointF(1.0f, 2.0f);
Method(box);

Unsafe.Unbox<PointF>(box).Y = 3.0f;
Method(box);

ref PointF point = ref Unsafe.Unbox<PointF>(box);
point.X = 4.0f;
point.Y = 5.0f;
Method(box);
```

The above reuses a single box of _24 bytes_, rather than _boxing_ the mutable value type three times and allocating _72 bytes_.

The method `Unbox<T>(object)` is not without reason in the `Unsafe` class, so be aware:

> [!CAUTION]
> Only use after careful performance analysis and do read the documentation thoroughly!

## Summary

Materializing my knowledge of _boxing_ and _unboxing_, and analyzing the performance implications of this concept, has led us to exploring techniques to avoid the potential overhead involved.
Thank you very much for reading this blog post.

## Would you like to know more?
- [Boxing and Unboxing (C# Programming Guide)][docs-dotnet-csharp-programming-guide-types-boxing-and-unboxing]

## Metadata
- Blog post **#2**
- Tags: dotnet;csharp;performance;runtime;box;unbox;struct;unsafe;memory;heap;stack
- Example: [BoxingUnboxing](./../code/Boxing-Unboxing/)
- Discussion: [Boxing and Unboxing #2](https://github.com/Flash0ver/dotnet-in-a-flash/discussions/2)
- History
  - **2026-12-25**: Initial publish

[`goto` top](#boxing-and-unboxing) | [Edit this page](https://github.com/Flash0ver/dotnet-in-a-flash/edit/main/blog/Boxing-Unboxing.md) (fixes and improvements are appreciated) | [Create a new issue](https://github.com/Flash0ver/dotnet-in-a-flash/issues/new?title=fix(boxing-unboxing):&body=Describe+the+problem+with+the+blog+post:+_Boxing-Unboxing_)

[csharp-advent]: https://csadvent.christmas
[docs-dotnet-csharp-programming-guide-types-boxing-and-unboxing]: https://learn.microsoft.com/dotnet/csharp/programming-guide/types/boxing-and-unboxing
