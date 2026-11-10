namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Converts numeric monetary amounts into Vietnamese written words for official accounting documents.
/// </summary>
public interface INumberToWordsConverter
{
    /// <summary>
    /// Converts a decimal VND amount into written Vietnamese words (e.g., 50000 -> "Năm mươi nghìn đồng chẵn").
    /// </summary>
    /// <param name="amount">Amount in VND.</param>
    /// <returns>Formatted Vietnamese text.</returns>
    string ConvertToVietnameseWords(decimal amount);
}

