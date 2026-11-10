using FluentAssertions;
using SmartParking.Payment.Infrastructure.Services;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class VietnameseNumberToWordsConverterTests
{
    private readonly VietnameseNumberToWordsConverter _converter = new();

    [Fact]
    public void ConvertToVietnameseWords_WhenZero_ShouldReturnKhongDongChan()
    {
        var result = _converter.ConvertToVietnameseWords(0);
        result.Should().Be("Không đồng chẵn.");
    }

    [Theory]
    [InlineData(10000, "Mười nghìn đồng chẵn.")]
    [InlineData(50000, "Năm mươi nghìn đồng chẵn.")]
    [InlineData(100000, "Một trăm nghìn đồng chẵn.")]
    [InlineData(1000000, "Một triệu đồng chẵn.")]
    public void ConvertToVietnameseWords_CommonRoundAmounts_ShouldReturnValidSentence(decimal amount, string expected)
    {
        var result = _converter.ConvertToVietnameseWords(amount);
        result.Should().Be(expected);
    }

    [Fact]
    public void ConvertToVietnameseWords_ComplexAmount_ShouldContainCorrectWords()
    {
        var amount = 1250000m;
        var result = _converter.ConvertToVietnameseWords(amount);
        result.Should().Contain("triệu");
        result.Should().Contain("trăm");
        result.Should().Contain("nghìn");
        result.Should().EndWith("đồng chẵn.");
    }

    [Fact]
    public void ConvertToVietnameseWords_NegativeAmount_ShouldStartWithAm()
    {
        var amount = -50000m;
        var result = _converter.ConvertToVietnameseWords(amount);
        result.Should().StartWith("Âm ");
    }
}

