using Microsoft.EntityFrameworkCore.Migrations;

namespace LabelStudio.Infrastructure.Persistence.Migrations;

/// <summary>Partes da migração StockManager que o EF Core não gera: conversão dos produtos existentes e proteção do histórico.</summary>
internal static class StockManagerData
{
    /// <summary>Identificador aleatório (UUID versão 4) no formato em que o EF Core grava um <see cref="Guid"/>.</summary>
    private const string NewGuid =
        "upper(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-4' || substr(hex(randomblob(2)), 2) || '-' "
        + "|| substr('89AB', (abs(random()) % 4) + 1, 1) || substr(hex(randomblob(2)), 2) || '-' || hex(randomblob(6)))";

    /// <summary>
    /// Cada produto da versão 1.0.0 vira um produto com uma única variação, com os mesmos identificadores: rascunhos e histórico de
    /// impressão os guardam. A tabela é recriada porque o SQLite não altera colunas nem inclui chaves estrangeiras.
    /// </summary>
    public static void ConvertProducts(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"""
            INSERT INTO "ProductFamilies" (
                "Id", "PublicId", "Name", "Code", "Description", "Brand", "Manufacturer", "Supplier", "Unit", "IsActive", "PriceCents",
                "MinimumStockThousandths", "Location", "Dimensions", "Notes", "CreatedAtUtc", "UpdatedAtUtc", "Version", "SearchText")
            SELECT "Id", {NewGuid}, "Name", "Code", '', '', '', '', 1, 1, "PriceCents",
                0, '', '', '', "CreatedAtUtc", "UpdatedAtUtc", 1, "SearchText"
            FROM "Products";
            """);

        migrationBuilder.CreateTable(
            name: "Products_New",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                PublicId = table.Column<Guid>(type: "TEXT", nullable: false),
                FamilyId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                Code = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false, collation: "NOCASE"),
                PriceCents = table.Column<long>(type: "INTEGER", nullable: true),
                PromotionalPriceCents = table.Column<long>(type: "INTEGER", nullable: true),
                HasOwnPrice = table.Column<bool>(type: "INTEGER", nullable: false),
                CostCents = table.Column<long>(type: "INTEGER", nullable: true),
                HasOwnCost = table.Column<bool>(type: "INTEGER", nullable: false),
                Size = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                Color = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Barcode = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false, collation: "NOCASE"),
                StockThousandths = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L),
                MinimumStockThousandths = table.Column<long>(type: "INTEGER", nullable: false),
                HasOwnMinimumStock = table.Column<bool>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                HasRepeatedCodes = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                SearchText = table.Column<string>(type: "TEXT", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Products", x => x.Id);
                table.ForeignKey(
                    name: "FK_Products_ProductFamilies_FamilyId",
                    column: x => x.FamilyId,
                    principalTable: "ProductFamilies",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // A versão 1.0.0 aceitava códigos repetidos. O primeiro de cada grupo fica exclusivo e os demais, sinalizados: trocar um código
        // sozinho invalidaria etiquetas já coladas.
        migrationBuilder.Sql($"""
            INSERT INTO "Products_New" (
                "Id", "PublicId", "FamilyId", "Name", "Code", "PriceCents", "HasOwnPrice", "HasOwnCost", "Size", "Color", "Barcode",
                "MinimumStockThousandths", "HasOwnMinimumStock", "IsActive", "HasRepeatedCodes", "CreatedAtUtc", "UpdatedAtUtc", "SearchText")
            SELECT "Id", {NewGuid}, "Id", "Name", "Code", "PriceCents", 0, 0, "Size", "Color", "Barcode",
                0, 0, 1,
                ("Code" <> '' AND row_number() OVER (PARTITION BY "Code" COLLATE NOCASE ORDER BY "Id") > 1)
                    OR ("Barcode" <> '' AND row_number() OVER (PARTITION BY "Barcode" COLLATE NOCASE ORDER BY "Id") > 1),
                "CreatedAtUtc", "UpdatedAtUtc", "SearchText"
            FROM "Products";
            """);

        // O identificador de um produto excluído não pode ser dado a outro: o histórico de impressão ainda o cita.
        migrationBuilder.Sql("""
            DELETE FROM sqlite_sequence WHERE name IN ('Products_New', 'ProductFamilies');
            INSERT INTO sqlite_sequence (name, seq) SELECT 'Products_New', seq FROM sqlite_sequence WHERE name = 'Products';
            INSERT INTO sqlite_sequence (name, seq) SELECT 'ProductFamilies', seq FROM sqlite_sequence WHERE name = 'Products';
            """);

        migrationBuilder.DropTable(name: "Products");
        migrationBuilder.RenameTable(name: "Products_New", newName: "Products");
        migrationBuilder.CreateIndex(
            name: "IX_Products_Barcode",
            table: "Products",
            column: "Barcode",
            unique: true,
            filter: "\"Barcode\" <> '' AND \"HasRepeatedCodes\" = 0");
        migrationBuilder.CreateIndex(
            name: "IX_Products_Code",
            table: "Products",
            column: "Code",
            unique: true,
            filter: "\"Code\" <> '' AND \"HasRepeatedCodes\" = 0");
        migrationBuilder.CreateIndex(name: "IX_Products_FamilyId", table: "Products", column: "FamilyId");
        migrationBuilder.CreateIndex(name: "IX_Products_PublicId", table: "Products", column: "PublicId", unique: true);
        migrationBuilder.CreateIndex(name: "IX_Products_SearchText", table: "Products", column: "SearchText");
    }

    /// <summary>O próprio banco recusa mudar ou apagar movimentações e apagar vendas, mesmo que um defeito no programa tente.</summary>
    public static void ProtectHistory(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TRIGGER "TR_StockMovements_NoUpdate" BEFORE UPDATE ON "StockMovements"
        BEGIN SELECT RAISE(ABORT, 'Movimentações de estoque não podem ser alteradas.'); END;

        CREATE TRIGGER "TR_StockMovements_NoDelete" BEFORE DELETE ON "StockMovements"
        BEGIN SELECT RAISE(ABORT, 'Movimentações de estoque não podem ser apagadas.'); END;

        CREATE TRIGGER "TR_Sales_NoDelete" BEFORE DELETE ON "Sales"
        BEGIN SELECT RAISE(ABORT, 'Vendas não podem ser apagadas.'); END;
        """);

    /// <summary>
    /// Recebimentos, caixas e lançamentos do caixa não são apagados: um engano é estornado ou explicado no fechamento.
    /// </summary>
    public static void ProtectCashAndReceipts(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TRIGGER "TR_PaymentReceipts_NoDelete" BEFORE DELETE ON "PaymentReceipts"
        BEGIN SELECT RAISE(ABORT, 'Recebimentos não podem ser apagados.'); END;

        CREATE TRIGGER "TR_CashSessions_NoDelete" BEFORE DELETE ON "CashSessions"
        BEGIN SELECT RAISE(ABORT, 'Caixas não podem ser apagados.'); END;

        CREATE TRIGGER "TR_CashEntries_NoDelete" BEFORE DELETE ON "CashEntries"
        BEGIN SELECT RAISE(ABORT, 'Lançamentos do caixa não podem ser apagados.'); END;
        """);

    /// <summary>Contas a pagar e pagamentos não são apagados: a conta lançada por engano é cancelada e o pagamento errado, estornado.</summary>
    public static void ProtectPayables(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TRIGGER "TR_Payables_NoDelete" BEFORE DELETE ON "Payables"
        BEGIN SELECT RAISE(ABORT, 'Contas a pagar não podem ser apagadas.'); END;

        CREATE TRIGGER "TR_PayablePayments_NoDelete" BEFORE DELETE ON "PayablePayments"
        BEGIN SELECT RAISE(ABORT, 'Pagamentos de contas não podem ser apagados.'); END;
        """);
}
