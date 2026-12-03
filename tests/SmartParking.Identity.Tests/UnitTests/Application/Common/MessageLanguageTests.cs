using System.Reflection;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Tests.UnitTests.Application.Common;

/// <summary>
/// Guards the team rule that every message shown to end users is Vietnamese and ends with a period.
/// </summary>
public class MessageLanguageTests
{
    private const string VietnameseLetters = "àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ";

    public static TheoryData<string, string> AllMessages()
    {
        var data = new TheoryData<string, string>();
        foreach (var type in new[] { typeof(AuthMessages), typeof(UserMessages), typeof(AdminUserMessages), typeof(CommonMessages) })
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral))
            {
                data.Add($"{type.Name}.{field.Name}", (string)field.GetRawConstantValue()!);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void Message_IsVietnamese_AndEndsWithPeriod(string name, string message)
    {
        Assert.True(message.ToLowerInvariant().Any(c => VietnameseLetters.Contains(c)), $"{name} is not Vietnamese: {message}");
        Assert.True(message.EndsWith('.'), $"{name} must end with a period: {message}");
    }
}
