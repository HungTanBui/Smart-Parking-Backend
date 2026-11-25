using System.Reflection;
using SmartParking.Parking.Application.Common.Constants;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Guards the team rule that every message shown to end users is Vietnamese and ends with a period.
/// </summary>
public class MessageLanguageTests
{
    private const string VietnameseLetters = "àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ";

    public static TheoryData<string, string> AllMessages()
    {
        var data = new TheoryData<string, string>();
        var messageTypes = typeof(ParkingLotMessages).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(ParkingLotMessages).Namespace && t.Name.EndsWith("Messages", StringComparison.Ordinal));

        foreach (var type in messageTypes)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(string)))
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
