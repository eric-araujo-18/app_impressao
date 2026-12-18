using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LabelStudio.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Atacado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Document",
                table: "StockMovements",
                type: "TEXT",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "IsWholesale",
                table: "SaleItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "WholesaleMinimumThousandths",
                table: "ProductFamilies",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "WholesalePriceCents",
                table: "ProductFamilies",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HidesPrice",
                table: "LabelRequestItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HidesWholesalePrice",
                table: "LabelRequestItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Document",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "IsWholesale",
                table: "SaleItems");

            migrationBuilder.DropColumn(
                name: "WholesaleMinimumThousandths",
                table: "ProductFamilies");

            migrationBuilder.DropColumn(
                name: "WholesalePriceCents",
                table: "ProductFamilies");

            migrationBuilder.DropColumn(
                name: "HidesPrice",
                table: "LabelRequestItems");

            migrationBuilder.DropColumn(
                name: "HidesWholesalePrice",
                table: "LabelRequestItems");
        }
    }
}
