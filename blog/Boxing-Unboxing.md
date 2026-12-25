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

As I am not very familiar with international holidays in general, I am also unfamiliar with _Boxing Day_ in particular. So I am about to make an off-by-one error by publishing this blog post about _Boxing_ (and _Unboxing_) one day early on `2026-12-25`.

## Boxing

When converting a [Value Type][docs-dotnet-csharp-language-reference-builtin-types-value-types] (`struct`) to an `object` or an `interface` that the type implements, either implicitly or explicitly, the value is boxed onto the managed heap. Each boxed value is a separate `System.Object`.

```CSharp
int number = 2026;
object @implicit = number;
var @explicit = (object)number;

Console.WriteLine($"ReferenceEquals: {Object.ReferenceEquals(@implicit, @explicit)}"); // ReferenceEquals: False
```

```CSharp
DateTimeOffset date = new(new DateOnly(2026, 12, 25), new TimeOnly(06, 00), TimeSpan.FromHours(1));
IFormattable @implicit = date;
var @explicit = (IFormattable)date;

Console.WriteLine($"Implicit: {@implicit.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture)}"); // Implicit: 2026-12-25 06:00:00.0000000
Console.WriteLine($"Explicit: {@explicit.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture)}"); // Explicit: 2026-12-25 06:00:00.0000000
```

For members receiving `object`, you can generally pass either a [Reference Type][docs-dotnet-csharp-language-reference-keywords-reference-types] (`class`) or a [Value Type][docs-dotnet-csharp-language-reference-builtin-types-value-types] (`struct`). You cannot pass a `ref struct`, though, such as `Span<T>` or `ReadOnlySpan<T>`, because such types cannot be boxed and must live only on the stack.

```CSharp
DateOnly date = new(2026, 12, 25);
TimeOnly time = new(06, 00, 00);
string text = String.Format(CultureInfo.InvariantCulture, "Date: {0}, Time: {1}", date, time);
Console.WriteLine(text); // Date: 12/25/2026, Time: 06:00
```

Although powerful, _boxing_ conversions are not free because a new, independent object is allocated on the heap:

```CSharp
int value = 1;
object box = value;
value = 2;

Console.WriteLine($"Value: {value}"); // Value: 2
Console.WriteLine($"Box: {box}"); // Box: 1
```

Let's gather evidence with `BenchmarkDotNet`, measuring both runtime duration and heap memory allocation.

> [!NOTE]
> [BenchmarkDotNet][benchmarkdotnet] is a framework for authoring and executing micro-benchmarks.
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

````markdown
```
BenchmarkDotNet v0.16.0-preview.2, Windows 10 (10.0.19045.7943/22H2/2022Update)
Intel Core i7-8550U CPU 1.80GHz (Max: 1.99GHz) (Kaby Lake R), 1 CPU, 8 logical and 4 physical cores
  DefaultJob : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
```

| Method                        | Mean      | Allocated |
|------------------------------ |----------:|----------:|
| Boxing_Int32_To_Object        |  4.517 ns |      24 B |
| Boxing_Int32_To_Interface     |  4.590 ns |      24 B |
````

To avoid these _boxing_ allocations, use generic types and members such as `List<T>`, `Span<T>`, and LINQ extension methods.

### Example: ImmutableArray

Let's take `ImmutableArray<T>` as an example. `ImmutableArray<T>` is a thin wrapper over an _SZ Array_, implemented as a `struct`, and none of its members allow mutation.
`ImmutableArray<T>` also implements the `IEnumerable<T>` interface, making it eligible for all the `System.Linq.Enumerable` extension methods. Because these invocations would incur an implicit _boxing_ operation to `IEnumerable<T>`, `System.Linq.ImmutableArrayExtensions` provides overloads for `ImmutableArray<T>` that avoid _boxing_, such as `Select` and `Where`. However, it does not currently provide a `Sum` overload, so the compiler binds to the `IEnumerable<T>` overload, which causes a _boxing_ allocation at runtime.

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

````markdown
```
BenchmarkDotNet v0.16.0-preview.2, Windows 10 (10.0.19045.7943/22H2/2022Update)
Intel Core i7-8550U CPU 1.80GHz (Max: 1.99GHz) (Kaby Lake R), 1 CPU, 8 logical and 4 physical cores
  DefaultJob : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
```

| Method             | Mean      | Allocated |
|------------------- |----------:|----------:|
| Sum_Enumerable     |  7.982 ns |         - |
| Sum_ImmutableArray | 21.080 ns |      24 B |
| Sum_Span           |  6.425 ns |         - |
````

The last benchmark shows an alternative using `AsSpan`.
Typically, conversion methods prefixed with `As` provide an allocation-free view over existing data, whereas conversion methods starting with `To` (e.g. `ToString`) often create a copy or another new representation. These prefixes do not guarantee allocation behavior for every API.

Additionally, the last benchmark also shows the use of [Generic Math][docs-dotnet-standard-generics-math]. Introduced in **.NET 7** (and previewed in **.NET 6**), _generic math_ comprises a set of generic interfaces that enable writing generic algorithms.
Historically, members of `System.Math` primarily operate on `double`, requiring a separate `System.MathF` type for `float`-based arithmetic. The `System.Linq.Enumerable.Sum` extension method even has five overloads (`int`, `long`, `float`, `double`, and `decimal`).
With _generic math_, you can write a single `Sum` method that works with every numeric type that satisfies the required generic interfaces. This eliminates the need to overload by numeric type, although you may still need to overload by collection type (for example, `T[]`, `IEnumerable<T>`, or `ReadOnlySpan<T>`) to combine broad support with high performance.

### Example: Logging

Consider this `ILogger` extension method: `Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(this ILogger logger, string? message, params object?[] args)`.
Passing `args` to format the message template not only allocates an `object` array but also boxes each value type passed in the array.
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

````markdown
```
BenchmarkDotNet v0.16.0-preview.2, Windows 10 (10.0.19045.7943/22H2/2022Update)
Intel Core i7-8550U CPU 1.80GHz (Max: 1.99GHz) (Kaby Lake R), 1 CPU, 8 logical and 4 physical cores
  DefaultJob : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3
```

| Method            | Mean      | Allocated |
|------------------ |----------:|----------:|
| Logger_Extensions | 50.195 ns |     120 B |
| Log_Method        |  4.859 ns |         - |
````

The 120 bytes allocated come from the implicitly created `params` `object` array: an `object[3]` (48 bytes), plus three _boxed_ `int` values (24 bytes each).

Source-generated logging utilizes `LoggerMessage.Define` and performs an `ILogger.IsEnabled(LogLevel)`-check to achieve the best performance.

### Example: TagList

As a final example of _boxing_, I want to highlight `System.Diagnostics.TagList`. `TagList` is a collection of `KeyValuePair<string, object?>` that is optimized for memory allocations by storing up to eight tags inline and creating a heap-backed store for all tags when a ninth tag is added.

When `TagList` was implemented, [a mistake was made][github-dotnet-runtime-issues-119394] that cannot be fixed without a binary-breaking change:
The implicit interface implementation of `IEnumerable<T>.GetEnumerator()` does not return the `struct`-based `TagList.Enumerator`; it returns an `IEnumerator<KeyValuePair<string, object?>>`. In contrast, `System.Collections.Generic.List<T>` provides a `GetEnumerator()` implementation that returns the nested `List<T>.Enumerator` value type, alongside explicit generic and non-generic interface implementations inherited from `IEnumerable<T>`.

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

This performance pattern (see `List<T>`) allows the compiler to lower [a `foreach` statement][docs-dotnet-csharp-language-reference-statements-iteration-statements-the-foreach-statement] to use the stack-allocated `List<T>.Enumerator`. But if the public method signature does not return the nested `struct` enumerator and instead instantiates it only in the method implementation (see `TagList`), an implicit _boxing_ allocation occurs.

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
  List<KeyValuePair<string, object?>>.Enumerator enumerator = list.GetEnumerator();
  try
  {
    while (enumerator.MoveNext())
    {
      KeyValuePair<string, object?> element = enumerator.Current;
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
  IEnumerator<KeyValuePair<string, object?>> enumerator = tags.GetEnumerator();
  try
  {
    while (enumerator.MoveNext())
    {
      KeyValuePair<string, object?> tag = enumerator.Current;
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

Also note that passing `TagList` _by reference_ (`ByRef` in _Visual Basic_) avoids copying this larger `struct`, which holds up to eight `KeyValuePair<string, object?>` values in its inline storage.

Iterating through a `TagList` with a `foreach` statement boxes this large `struct` when the instantiated `TagList.Enumerator` is converted to an `IEnumerator<T>`.
Don't worry, though: **.NET 10** provides a solution.
The JIT can now apply _devirtualization_ (and possibly _inlining_) - powered by _Dynamic PGO_ (_profile-guided optimization_) - to "see through" the interface signature and identify the actual `struct`-based enumerator type.
You can read more in the infamous [Performance Improvements in .NET 10][blog-dotnet-performance-improvements-in-net-10] blog post.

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

````markdown
```
BenchmarkDotNet v0.16.0-preview.2, Windows 10 (10.0.19045.7943/22H2/2022Update)
Intel Core i7-8550U CPU 1.80GHz (Max: 1.99GHz) (Kaby Lake R), 1 CPU, 8 logical and 4 physical cores
  .NET 9.0  : .NET 9.0.11 (9.0.11, 9.0.1125.51716), X64 RyuJIT x86-64-v3
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
```

| Method                     | Runtime   | Mean      | Allocated |
|--------------------------- |---------- |----------:|----------:|
| Iterate_List_Enumerator    | .NET 9.0  |  6.042 ns |         - |
| Iterate_List_Enumerator    | .NET 10.0 |  4.047 ns |         - |
|                            |           |           |           |
| Iterate_TagList_Enumerator | .NET 9.0  | 43.482 ns |     168 B |
| Iterate_TagList_Enumerator | .NET 10.0 | 26.124 ns |         - |
````

There is so much more that can be discussed about `TagList`. But this is a post for another time.

## Unboxing

_Unboxing_ is the inverse operation: extracting a value type from an `object` or an implemented `interface` and copying it into a value-type variable, which may reside on the stack.
It is always explicit because it may fail with a `NullReferenceException` or an `InvalidCastException`.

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

You can avoid a potential `InvalidCastException` with a defensive type cast:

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

Like _boxing_, _unboxing_ is not free. It does not cause additional heap allocations, but it still performs a relatively expensive type cast.

### Example: Unsafe

Is any of my blog posts complete without entering the danger zone? Hmm ... I should think about that sometime, but it is not this day ... anyway.
When a member that receives an `object` is invoked repeatedly with values of the same value type, you might consider using [System.Runtime.CompilerServices.Unsafe.Unbox<T>(object)][docs-dotnet-api-system-runtime-compilerservices-unsafe-unbox] on a hot path.
`Unsafe.Unbox<T>(object)` returns a _mutable reference_ to the boxed value, allowing you to modify and reuse the same box.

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

The example above reuses a single 24-byte box instead of boxing the mutable value type three times and allocating 72 bytes.

The method `Unbox<T>(object)` is not without reason in the `Unsafe` class, so be aware:

> [!CAUTION]
> Only use after careful performance analysis and do read the documentation thoroughly!

## Summary

By reviewing my understanding of _boxing_ and _unboxing_ and analyzing their performance implications, we explored techniques for avoiding the potential overhead.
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
[benchmarkdotnet]: https://benchmarkdotnet.org/
[docs-dotnet-standard-generics-math]: https://learn.microsoft.com/dotnet/standard/generics/math?wt.mc_id=DT-MVP-5005026
[docs-dotnet-csharp-language-reference-builtin-types-value-types]: https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/value-types?wt.mc_id=DT-MVP-5005026
[docs-dotnet-csharp-language-reference-keywords-reference-types]: https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/reference-types?wt.mc_id=DT-MVP-5005026
[docs-dotnet-api-system-runtime-compilerservices-unsafe-unbox]: https://learn.microsoft.com/dotnet/api/system.runtime.compilerservices.unsafe.unbox?wt.mc_id=DT-MVP-5005026
[docs-dotnet-csharp-language-reference-statements-iteration-statements-the-foreach-statement]: https://learn.microsoft.com/dotnet/csharp/language-reference/statements/iteration-statements?wt.mc_id=DT-MVP-5005026#the-foreach-statement
[docs-dotnet-csharp-programming-guide-types-boxing-and-unboxing]: https://learn.microsoft.com/dotnet/csharp/programming-guide/types/boxing-and-unboxing?wt.mc_id=DT-MVP-5005026
[blog-dotnet-performance-improvements-in-net-10]: https://devblogs.microsoft.com/dotnet/performance-improvements-in-net-10/?wt.mc_id=DT-MVP-5005026
[github-dotnet-runtime-issues-119394]: https://github.com/dotnet/runtime/issues/119394
