using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics.Tensors;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Running;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

Console.WriteLine("Hello, World!");

// IConfig config = ManualConfig.Create(DefaultConfig.Default)
// 	.AddDiagnoser(new MemoryDiagnoser(new MemoryDiagnoserConfig(false)))
// 	.HideColumns("Error", "StdDev");

_ = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, null);

[ShortRunJob]
public class BoxingUnboxingBenchmarks
{
	private int _number;
	private object _object;
	private IFormattable _interface;

	[GlobalSetup]
	public void Setup()
	{
		_number = 2026;
		_object = 2026;
		_interface = 2026;
	}

	[Benchmark]
	public object Boxing_Int32_To_Object()
	{
		return _number;
	}

	[Benchmark]
	public IFormattable Boxing_Int32_To_Interface()
	{
		return _number;
	}

	[Benchmark]
	public int Unboxing_Int32_From_Object()
	{
		return (int)_object;
	}

	[Benchmark]
	public int Unboxing_Int32_From_Interface()
	{
		return (int)_interface;
	}
}

[ShortRunJob]
public class CollectionBenchmarks
{
	private ImmutableArray<int> _array;
	private IEnumerable<int> _enumerable;

	[GlobalSetup]
	public void Setup()
	{
		_array = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
		_enumerable = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
	}

	[Benchmark]
	public int Sum_Enumerable()
	{
		return _enumerable.Sum();
	}

	[Benchmark]
	public int Sum_ImmutableArray()
	{
		return _array.Sum();
	}

#if NET10_0_OR_GREATER
	[Benchmark]
	public int Sum_Span()
	{
		ReadOnlySpan<int> span = _array.AsSpan();
		return TensorPrimitives.Sum(span);
	}
#endif
}

[ShortRunJob]
public partial class LoggingBenchmarks
{
	private ILogger<LoggingBenchmarks> _logger;
	private DateOnly _date;

	[GlobalSetup]
	public void Setup()
	{
		_logger = NullLogger<LoggingBenchmarks>.Instance;
		_date = new DateOnly(2026, 12, 25);
	}

	[Benchmark]
	[SuppressMessage("Performance", "CA1848:Use the LoggerMessage delegates", Justification = "Benchmark")]
	[SuppressMessage("Performance", "CA1873:Avoid potentially expensive logging", Justification = "Benchmark")]
	public void Logger_Extensions()
	{
		_logger.LogInformation("Year: {Year} - Month: {Month} - Day: {Day}", _date.Year, _date.Month, _date.Day);
	}

	[Benchmark]
	public void Log_Method()
	{
		LogDate(_date.Year, _date.Month, _date.Day);
	}

	[LoggerMessage(LogLevel.Information, "Year: {Year} - Month: {Month} - Day: {Day}")]
	private partial void LogDate(int year, int month, int day);
}

[ShortRunJob]
[MemoryDiagnoser]
public class ForEachBenchmarks
{
	private List<KeyValuePair<string, object?>> _list;
	private TagList _tags;

	[GlobalSetup]
	public void Setup()
	{
		_list =
		[
			new KeyValuePair<string, object?>("key.one", "value-1"),
			new KeyValuePair<string, object?>("key.two", "value-2"),
		];
		_tags = new TagList()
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

	[Benchmark]
	public KeyValuePair<string, object?> Iterate_TagList_Indexer()
	{
		KeyValuePair<string, object?> last = default;

		for (int index = 0; index < _tags.Count; index++)
		{
			KeyValuePair<string, object?> tag = _tags[index];
			last = tag;
		}

		return last;
	}

	[Benchmark]
	public KeyValuePair<string, object?> Iterate_List_Indexer()
	{
		KeyValuePair<string, object?> last = default;

		for (int index = 0; index < _list.Count; index++)
		{
			KeyValuePair<string, object?> tag = _list[index];
			last = tag;
		}

		return last;
	}
}

[ShortRunJob]
public class AllocationBenchmarks
{
	[Benchmark]
	public object Object()
	{
		return new object();
	}

	[Benchmark]
	public object[] Array_3()
	{
		return new object[3];
	}
}
