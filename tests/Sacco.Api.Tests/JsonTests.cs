using System.Buffers;
using System.Text;
using System.Text.Json;
using Sacco.Api.Hosting;
using Sacco.Api.Json;
using Sacco.Domain.Common;

namespace Sacco.Api.Tests;

/// <summary>Money and rates travel as strings, exactly (docs/13 §5); enums as upper snake codes.</summary>
public class JsonTests
{
    private static readonly JsonSerializerOptions Options = JsonSetup.Apply(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public void reads_a_decimal_string_split_across_segments()
    {
        var sequence = Segments(Encoding.UTF8.GetBytes("\"12345"), Encoding.UTF8.GetBytes("67.89\""));
        var reader = new Utf8JsonReader(sequence);
        reader.Read().ShouldBeTrue();
        reader.HasValueSequence.ShouldBeTrue();

        new DecimalStringConverter().Read(ref reader, typeof(decimal), Options).ShouldBe(1234567.89m);
    }

    [Theory]
    [InlineData("\"1250.10\"", "1250.10")]
    [InlineData("\"-0.5\"", "-0.5")]
    [InlineData("\"0\"", "0")]
    [InlineData("\"1234567890123456789012345.678\"", "1234567890123456789012345.678")]
    [InlineData("\"0.000001\"", "0.000001")]
    public void reads_and_writes_exactly(string json, string expected)
    {
        var value = JsonSerializer.Deserialize<decimal>(json, Options);
        value.ToString(System.Globalization.CultureInfo.InvariantCulture).ShouldBe(expected);
        JsonSerializer.Serialize(value, Options).ShouldBe($"\"{expected}\"");
    }

    [Fact]
    public void writes_without_an_exponent() => JsonSerializer.Serialize(0.0000001m, Options).ShouldBe("\"0.0000001\"");

    [Theory]
    [InlineData("1250.10")]
    [InlineData("\"1e3\"")]
    [InlineData("\"1,250.00\"")]
    [InlineData("\" 12\"")]
    [InlineData("\"+12\"")]
    [InlineData("\"12.\"")]
    [InlineData("\".5\"")]
    [InlineData("\"\"")]
    [InlineData("\"79228162514264337593543950336\"")]
    [InlineData("\"0.12345678901234567890123456789\"")]
    [InlineData("null")]
    public void refuses_anything_but_a_plain_decimal_string(string json) =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<decimal>(json, Options));

    [Fact]
    public void nullable_money_allows_null() => JsonSerializer.Deserialize<decimal?>("null", Options).ShouldBeNull();

    [Fact]
    public void enums_are_upper_snake_codes()
    {
        JsonSerializer.Serialize(RecordStatus.PendingApproval, Options).ShouldBe("\"PENDING_APPROVAL\"");
        JsonSerializer.Deserialize<RecordStatus>("\"PENDING_APPROVAL\"", Options).ShouldBe(RecordStatus.PendingApproval);
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<RecordStatus>("1", Options));
    }

    [Fact]
    public void numbers_are_never_read_from_strings() =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<int>("\"12\"", Options));

    private static ReadOnlySequence<byte> Segments(byte[] first, byte[] second)
    {
        var head = new Segment(first);
        var tail = head.Append(second);
        return new ReadOnlySequence<byte>(head, 0, tail, second.Length);
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory) => Memory = memory;

        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }
}
