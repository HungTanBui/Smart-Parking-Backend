using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Payment.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVatClassificationAndTenPercentVat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateSequence(
                name: "PaymentReceiptNumberSeq",
                schema: "dbo");

            migrationBuilder.CreateSequence(
                name: "VatInvoiceNumberSeq",
                schema: "dbo");

            migrationBuilder.AlterColumn<string>(
                name: "BuyerTaxCode",
                table: "VatInvoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "BuyerCompanyName",
                table: "VatInvoices",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(255)",
                oldMaxLength: 255);

            migrationBuilder.AlterColumn<string>(
                name: "BuyerAddress",
                table: "VatInvoices",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500);

            migrationBuilder.AddColumn<string>(
                name: "BuyerCitizenId",
                table: "VatInvoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerPhone",
                table: "VatInvoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceType",
                table: "VatInvoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Corporate");

            migrationBuilder.AddColumn<decimal>(
                name: "PreTaxAmount",
                table: "PaymentReceipts",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatAmount",
                table: "PaymentReceipts",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatRate",
                table: "PaymentReceipts",
                type: "decimal(5,4)",
                precision: 5,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            // Backfill legacy receipts: 0% VAT for WalletTopup, 10% tax-inclusive VND-rounded VAT for service payments.
            migrationBuilder.Sql(@"
                UPDATE [PaymentReceipts]
                SET [VatRate] = CASE WHEN [PaymentType] = N'WalletTopup' THEN 0 ELSE 0.1000 END,
                    [PreTaxAmount] = CASE WHEN [PaymentType] = N'WalletTopup' THEN [Amount] ELSE ROUND([Amount] / 1.10, 0) END,
                    [VatAmount] = CASE WHEN [PaymentType] = N'WalletTopup' THEN 0 ELSE [Amount] - ROUND([Amount] / 1.10, 0) END;

                DECLARE @nextInv BIGINT = (SELECT ISNULL(COUNT_BIG(*), 0) + 1 FROM [VatInvoices]);
                DECLARE @nextRec BIGINT = (SELECT ISNULL(COUNT_BIG(*), 0) + 1 FROM [PaymentReceipts]);
                DECLARE @sqlInv NVARCHAR(200) = N'ALTER SEQUENCE [dbo].[VatInvoiceNumberSeq] RESTART WITH ' + CAST(@nextInv AS NVARCHAR(20));
                DECLARE @sqlRec NVARCHAR(200) = N'ALTER SEQUENCE [dbo].[PaymentReceiptNumberSeq] RESTART WITH ' + CAST(@nextRec AS NVARCHAR(20));
                EXEC sp_executesql @sqlInv;
                EXEC sp_executesql @sqlRec;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyerCitizenId",
                table: "VatInvoices");

            migrationBuilder.DropColumn(
                name: "BuyerPhone",
                table: "VatInvoices");

            migrationBuilder.DropColumn(
                name: "InvoiceType",
                table: "VatInvoices");

            migrationBuilder.DropColumn(
                name: "PreTaxAmount",
                table: "PaymentReceipts");

            migrationBuilder.DropColumn(
                name: "VatAmount",
                table: "PaymentReceipts");

            migrationBuilder.DropColumn(
                name: "VatRate",
                table: "PaymentReceipts");

            migrationBuilder.DropSequence(
                name: "PaymentReceiptNumberSeq",
                schema: "dbo");

            migrationBuilder.DropSequence(
                name: "VatInvoiceNumberSeq",
                schema: "dbo");

            migrationBuilder.AlterColumn<string>(
                name: "BuyerTaxCode",
                table: "VatInvoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "BuyerCompanyName",
                table: "VatInvoices",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(255)",
                oldMaxLength: 255,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "BuyerAddress",
                table: "VatInvoices",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500,
                oldNullable: true);
        }
    }
}
