using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.AcceptLotPolicy;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.SaveLotPolicyDraft;

namespace SmartParking.Parking.Tests.ParkingPolicies;

/// <summary>Boundaries of the draft policy validator (no database).</summary>
public class SaveLotPolicyDraftValidatorTests
{
    private static readonly LotCaller Manager = new(Guid.NewGuid(), IsAdmin: false, IsManager: true, IsStaff: false);
    private readonly SaveLotPolicyDraftCommandValidator _validator = new();

    /// <summary>
    /// Builds a command with the given title and clauses.
    /// </summary>
    /// <param name="title">Policy title.</param>
    /// <param name="clauses">Clauses; null sends no list.</param>
    /// <returns>The command.</returns>
    private static SaveLotPolicyDraftCommand Command(string? title, IReadOnlyList<PolicyClauseInput?>? clauses) =>
        new(Manager, Guid.NewGuid(), title, clauses);

    /// <summary>
    /// Builds <paramref name="count"/> valid clauses.
    /// </summary>
    /// <param name="count">Number of clauses.</param>
    /// <returns>The clauses.</returns>
    private static List<PolicyClauseInput?> Clauses(int count) =>
        Enumerable.Range(1, count).Select(i => (PolicyClauseInput?)new PolicyClauseInput($"Điều {i}", "Nội dung.")).ToList();

    /// <summary>
    /// Names of the properties that failed validation.
    /// </summary>
    /// <param name="command">The command to validate.</param>
    /// <returns>Failed property names.</returns>
    private List<string> Errors(SaveLotPolicyDraftCommand command) =>
        _validator.Validate(command).Errors.Select(e => e.PropertyName).ToList();

    /// <summary>
    /// Clause count boundaries: 1 and 30 pass, 0 and 31 fail.
    /// </summary>
    /// <param name="count">Number of clauses.</param>
    /// <param name="valid">Whether the command should pass.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void ClauseCount_Boundaries(int count, bool valid)
    {
        // Act
        var errors = Errors(Command("Nội quy", Clauses(count)));

        // Assert
        if (valid) errors.Should().BeEmpty();
        else errors.Should().Equal("Clauses");
    }

    /// <summary>
    /// A missing clause list is rejected.
    /// </summary>
    [Fact]
    public void MissingClauseList_IsRejected()
    {
        // Act
        var errors = Errors(Command("Nội quy", null));

        // Assert
        errors.Should().Equal("Clauses");
    }

    /// <summary>
    /// Policy title length boundaries: 200 passes, 201 fails.
    /// </summary>
    /// <param name="length">Title length.</param>
    /// <param name="valid">Whether the command should pass.</param>
    [Theory]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void PolicyTitle_LengthBoundaries(int length, bool valid)
    {
        // Act
        var errors = Errors(Command(new string('a', length), Clauses(1)));

        // Assert
        if (valid) errors.Should().BeEmpty();
        else errors.Should().Equal("Title");
    }

    /// <summary>
    /// Clause title length boundaries: 200 passes, 201 fails.
    /// </summary>
    /// <param name="length">Clause title length.</param>
    /// <param name="valid">Whether the command should pass.</param>
    [Theory]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void ClauseTitle_LengthBoundaries(int length, bool valid)
    {
        // Act
        var errors = Errors(Command("Nội quy", [new PolicyClauseInput(new string('a', length), "Nội dung.")]));

        // Assert
        if (valid) errors.Should().BeEmpty();
        else errors.Should().Equal("Clauses[0].title");
    }

    /// <summary>
    /// Clause body length boundaries: 2000 passes, 2001 fails.
    /// </summary>
    /// <param name="length">Clause body length.</param>
    /// <param name="valid">Whether the command should pass.</param>
    [Theory]
    [InlineData(2000, true)]
    [InlineData(2001, false)]
    public void ClauseBody_LengthBoundaries(int length, bool valid)
    {
        // Act
        var errors = Errors(Command("Nội quy", [new PolicyClauseInput("Điều 1", new string('a', length))]));

        // Assert
        if (valid) errors.Should().BeEmpty();
        else errors.Should().Equal("Clauses[0].body");
    }

    /// <summary>
    /// Surrounding whitespace does not count towards the length limits.
    /// </summary>
    [Fact]
    public void Lengths_AreCountedAfterTrimming()
    {
        // Arrange
        var padded = $"   {new string('a', 2000)}   ";

        // Act
        var errors = Errors(Command($"  {new string('a', 200)}  ", [new PolicyClauseInput("Điều 1", padded)]));

        // Assert
        errors.Should().BeEmpty();
    }

    /// <summary>
    /// Blank title, clause title and clause body are rejected as required.
    /// </summary>
    /// <param name="blank">A null, empty or whitespace-only text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t")]
    public void BlankTexts_AreRequired(string? blank)
    {
        // Act
        var titleErrors = Errors(Command(blank, Clauses(1)));
        var clauseErrors = Errors(Command("Nội quy", [new PolicyClauseInput(blank, blank)]));

        // Assert
        titleErrors.Should().Equal("Title");
        clauseErrors.Should().BeEquivalentTo(["Clauses[0].title", "Clauses[0].body"]);
    }

    /// <summary>
    /// A null entry in the clause list is rejected.
    /// </summary>
    [Fact]
    public void NullClauseEntry_IsRejected()
    {
        // Act
        var errors = Errors(Command("Nội quy", [null]));

        // Assert
        errors.Should().Equal("Clauses[0]");
    }

    /// <summary>
    /// Control characters other than line feed and tab are rejected in every text field.
    /// </summary>
    /// <param name="control">Text containing a control character.</param>
    [Theory]
    [InlineData("\u0000")]
    [InlineData("\u0007")]
    [InlineData("\u001b[31m")]
    [InlineData("\u007f")]
    [InlineData("\u0085")]
    public void ControlCharacters_AreRejected_Everywhere(string control)
    {
        // Act
        var titleErrors = Errors(Command($"Nội{control}quy", Clauses(1)));
        var clauseErrors = Errors(Command("Nội quy", [new PolicyClauseInput($"Điều{control}1", $"Nội{control}dung")]));

        // Assert
        titleErrors.Should().Equal("Title");
        clauseErrors.Should().BeEquivalentTo(["Clauses[0].title", "Clauses[0].body"]);
    }

    /// <summary>
    /// Invisible format characters (zero-width, bidirectional marks, overrides and isolates, soft hyphen, BOM)
    /// are rejected in every text field: they can hide or reorder the text a customer agrees to.
    /// </summary>
    /// <param name="format">A Unicode format character.</param>
    [Theory]
    [InlineData("​")]
    [InlineData("‍")]
    [InlineData("‎")]
    [InlineData("‏")]
    [InlineData("‪")]
    [InlineData("‮")]
    [InlineData("⁦")]
    [InlineData("⁩")]
    [InlineData("­")]
    [InlineData("﻿")]
    public void FormatCharacters_AreRejected_Everywhere(string format)
    {
        // Act
        var titleErrors = Errors(Command($"Nội{format}quy", Clauses(1)));
        var clauseErrors = Errors(Command("Nội quy", [new PolicyClauseInput($"Điều{format}1", $"Nội{format}dung")]));

        // Assert
        titleErrors.Should().Equal("Title");
        clauseErrors.Should().BeEquivalentTo(["Clauses[0].title", "Clauses[0].body"]);
    }

    /// <summary>
    /// Line feeds and tabs are allowed in a clause body.
    /// </summary>
    [Fact]
    public void LineFeedAndTab_AreAllowed()
    {
        // Act
        var errors = Errors(Command("Nội quy", [new PolicyClauseInput("Điều 1", "Dòng 1\n\tDòng 2 có **đậm**.")]));

        // Assert
        errors.Should().BeEmpty();
    }

    /// <summary>
    /// CR LF and lone CR (text pasted from Word or Windows) become line feeds before validation,
    /// in the title and in every clause, so they are accepted instead of rejected as control characters.
    /// </summary>
    /// <param name="lineBreak">Line break as pasted.</param>
    [Theory]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void PastedLineBreaks_AreNormalizedToLineFeed_BeforeValidation(string lineBreak)
    {
        // Act
        var command = Command($"Nội{lineBreak}quy", [new PolicyClauseInput($"Điều{lineBreak}1", $"Dòng 1{lineBreak}Dòng 2")]);
        var errors = Errors(command);

        // Assert
        errors.Should().BeEmpty();
        command.Title.Should().Be("Nội\nquy");
        command.Clauses![0]!.Title.Should().Be("Điều\n1");
        command.Clauses[0]!.Body.Should().Be("Dòng 1\nDòng 2");
    }

    /// <summary>
    /// A CR LF counts as one character after normalization, so a body at the limit is not pushed over it.
    /// </summary>
    [Fact]
    public void PastedLineBreaks_CountAsOneCharacter_ForTheLengthLimit()
    {
        // Arrange: 2000 characters once CR LF becomes LF, 2001 before
        var body = new string('a', 1000) + "\r\n" + new string('a', 999);

        // Act
        var errors = Errors(Command("Nội quy", [new PolicyClauseInput("Điều 1", body)]));

        // Assert
        errors.Should().BeEmpty();
    }

    /// <summary>
    /// The acceptance validator requires a non-empty version id.
    /// </summary>
    [Fact]
    public void AcceptValidator_RequiresVersionId()
    {
        // Arrange
        var validator = new AcceptLotPolicyCommandValidator();

        // Act
        var empty = validator.Validate(new AcceptLotPolicyCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty));
        var set = validator.Validate(new AcceptLotPolicyCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

        // Assert
        empty.Errors.Select(e => e.PropertyName).Should().Equal("PolicyVersionId");
        set.IsValid.Should().BeTrue();
    }
}
