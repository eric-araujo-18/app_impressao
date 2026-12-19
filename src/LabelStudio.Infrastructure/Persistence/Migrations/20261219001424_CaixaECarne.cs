using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LabelStudio.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaixaECarne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "InstallmentNumber",
                table: "SalePayments",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CashSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Number = table.Column<long>(type: "INTEGER", nullable: false),
                    OpenedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    OpenedBy = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    OpeningAmountCents = table.Column<long>(type: "INTEGER", nullable: false),
                    OpeningSource = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    OpeningNotes = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosedBy = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    ExpectedAmountCents = table.Column<long>(type: "INTEGER", nullable: true),
                    CountedAmountCents = table.Column<long>(type: "INTEGER", nullable: true),
                    LeftInDrawerCents = table.Column<long>(type: "INTEGER", nullable: true),
                    ClosingNotes = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    OpenMarker = table.Column<int>(type: "INTEGER", nullable: true, computedColumnSql: "CASE WHEN \"ClosedAtUtc\" IS NULL THEN 1 END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashSessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PaymentReceipts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SalePaymentId = table.Column<int>(type: "INTEGER", nullable: false),
                    SaleId = table.Column<int>(type: "INTEGER", nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    RegisteredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AmountCents = table.Column<long>(type: "INTEGER", nullable: false),
                    Method = table.Column<int>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    RegisteredBy = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    ReversedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReversedBy = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    ReversalReason = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentReceipts_SalePayments_SalePaymentId",
                        column: x => x.SalePaymentId,
                        principalTable: "SalePayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentReceipts_Sales_SaleId",
                        column: x => x.SaleId,
                        principalTable: "Sales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CashEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CashSessionId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    AmountCents = table.Column<long>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RegisteredBy = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CashEntries_CashSessions_CashSessionId",
                        column: x => x.CashSessionId,
                        principalTable: "CashSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SalePayments_DueDate",
                table: "SalePayments",
                column: "DueDate");

            migrationBuilder.CreateIndex(
                name: "IX_CashEntries_CashSessionId",
                table: "CashEntries",
                column: "CashSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_CashEntries_OccurredAtUtc",
                table: "CashEntries",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_CashSessions_Number",
                table: "CashSessions",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashSessions_Open",
                table: "CashSessions",
                column: "OpenMarker",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashSessions_OpenedAtUtc",
                table: "CashSessions",
                column: "OpenedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentReceipts_BatchId",
                table: "PaymentReceipts",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentReceipts_RegisteredAtUtc",
                table: "PaymentReceipts",
                column: "RegisteredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentReceipts_SaleId",
                table: "PaymentReceipts",
                column: "SaleId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentReceipts_SalePaymentId",
                table: "PaymentReceipts",
                column: "SalePaymentId");

            StockManagerData.ProtectCashAndReceipts(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CashEntries");

            migrationBuilder.DropTable(
                name: "PaymentReceipts");

            migrationBuilder.DropTable(
                name: "CashSessions");

            migrationBuilder.DropIndex(
                name: "IX_SalePayments_DueDate",
                table: "SalePayments");

            migrationBuilder.DropColumn(
                name: "InstallmentNumber",
                table: "SalePayments");
        }
    }
}
