using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LabelStudio.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ApplicationSettings",
                columns: table => new
                {
                    Key = table.Column<string>(type: "TEXT", nullable: false),
                    Value = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApplicationSettings", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "LabelTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    LabelWidthMm = table.Column<double>(type: "REAL", nullable: false),
                    LabelHeightMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginLeftMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginTopMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginRightMm = table.Column<double>(type: "REAL", nullable: false),
                    MarginBottomMm = table.Column<double>(type: "REAL", nullable: false),
                    Orientation = table.Column<int>(type: "INTEGER", nullable: false),
                    LabelsPerComposition = table.Column<int>(type: "INTEGER", nullable: false),
                    Arrangement = table.Column<int>(type: "INTEGER", nullable: false),
                    SpacingMm = table.Column<double>(type: "REAL", nullable: false),
                    SideMarginMm = table.Column<double>(type: "REAL", nullable: false),
                    StackedFeed = table.Column<int>(type: "INTEGER", nullable: false),
                    ContentMode = table.Column<int>(type: "INTEGER", nullable: false),
                    DefaultStoreName = table.Column<string>(type: "TEXT", nullable: false),
                    PreferredSpeedIps = table.Column<int>(type: "INTEGER", nullable: true),
                    PreferredDarkness = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SearchText = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabelTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PrinterConfigurations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    ProfileId = table.Column<string>(type: "TEXT", nullable: false),
                    ConnectionKind = table.Column<int>(type: "INTEGER", nullable: false),
                    QueueName = table.Column<string>(type: "TEXT", nullable: false),
                    Host = table.Column<string>(type: "TEXT", nullable: false),
                    TcpPort = table.Column<int>(type: "INTEGER", nullable: false),
                    SerialPortName = table.Column<string>(type: "TEXT", nullable: false),
                    SerialBaudRate = table.Column<int>(type: "INTEGER", nullable: false),
                    Language = table.Column<int>(type: "INTEGER", nullable: false),
                    OutputStyle = table.Column<int>(type: "INTEGER", nullable: false),
                    Dpi = table.Column<int>(type: "INTEGER", nullable: false),
                    PrintableWidthOverrideMm = table.Column<double>(type: "REAL", nullable: true),
                    SpeedIps = table.Column<int>(type: "INTEGER", nullable: true),
                    Darkness = table.Column<int>(type: "INTEGER", nullable: true),
                    Sensing = table.Column<int>(type: "INTEGER", nullable: false),
                    MediaGapMm = table.Column<double>(type: "REAL", nullable: false),
                    Method = table.Column<int>(type: "INTEGER", nullable: false),
                    PostPrint = table.Column<int>(type: "INTEGER", nullable: false),
                    TearOffAdjustMm = table.Column<double>(type: "REAL", nullable: true),
                    OffsetXMm = table.Column<double>(type: "REAL", nullable: false),
                    OffsetYMm = table.Column<double>(type: "REAL", nullable: false),
                    QueryStatusAfterPrint = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrinterConfigurations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PrintHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    RequestedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PrinterName = table.Column<string>(type: "TEXT", nullable: false),
                    PrinterModel = table.Column<string>(type: "TEXT", nullable: false),
                    Connection = table.Column<string>(type: "TEXT", nullable: false),
                    Language = table.Column<int>(type: "INTEGER", nullable: false),
                    TemplateName = table.Column<string>(type: "TEXT", nullable: false),
                    Products = table.Column<string>(type: "TEXT", nullable: false),
                    LabelsPerComposition = table.Column<int>(type: "INTEGER", nullable: false),
                    Copies = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalLabels = table.Column<int>(type: "INTEGER", nullable: false),
                    Settings = table.Column<string>(type: "TEXT", nullable: false),
                    DocumentJson = table.Column<string>(type: "TEXT", nullable: false),
                    Outcome = table.Column<int>(type: "INTEGER", nullable: false),
                    ResultMessage = table.Column<string>(type: "TEXT", nullable: false),
                    JobReference = table.Column<string>(type: "TEXT", nullable: false),
                    SearchText = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrintHistory", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Products",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Code = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    PriceCents = table.Column<long>(type: "INTEGER", nullable: true),
                    Size = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Color = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Barcode = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SearchText = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Products", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LabelElements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LabelTemplateId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    XMm = table.Column<double>(type: "REAL", nullable: false),
                    YMm = table.Column<double>(type: "REAL", nullable: false),
                    WidthMm = table.Column<double>(type: "REAL", nullable: false),
                    HeightMm = table.Column<double>(type: "REAL", nullable: false),
                    ZIndex = table.Column<int>(type: "INTEGER", nullable: false),
                    IsVisible = table.Column<bool>(type: "INTEGER", nullable: false),
                    FontFamily = table.Column<string>(type: "TEXT", nullable: false),
                    FontSizePt = table.Column<double>(type: "REAL", nullable: false),
                    IsBold = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsItalic = table.Column<bool>(type: "INTEGER", nullable: false),
                    Alignment = table.Column<int>(type: "INTEGER", nullable: false),
                    Highlight = table.Column<int>(type: "INTEGER", nullable: false),
                    LetterSpacingPt = table.Column<double>(type: "REAL", nullable: false),
                    LineSpacing = table.Column<double>(type: "REAL", nullable: false),
                    AutoShrink = table.Column<bool>(type: "INTEGER", nullable: false),
                    Prefix = table.Column<string>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    Symbology = table.Column<int>(type: "INTEGER", nullable: false),
                    BarcodeSource = table.Column<int>(type: "INTEGER", nullable: false),
                    ShowBarcodeText = table.Column<bool>(type: "INTEGER", nullable: false),
                    BarcodeModuleMm = table.Column<double>(type: "REAL", nullable: true),
                    StrokeMm = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabelElements", x => new { x.LabelTemplateId, x.Id });
                    table.ForeignKey(
                        name: "FK_LabelElements_LabelTemplates_LabelTemplateId",
                        column: x => x.LabelTemplateId,
                        principalTable: "LabelTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LabelTemplates_SearchText",
                table: "LabelTemplates",
                column: "SearchText",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PrintHistory_RequestedAtUtc",
                table: "PrintHistory",
                column: "RequestedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Products_SearchText",
                table: "Products",
                column: "SearchText");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApplicationSettings");

            migrationBuilder.DropTable(
                name: "LabelElements");

            migrationBuilder.DropTable(
                name: "PrinterConfigurations");

            migrationBuilder.DropTable(
                name: "PrintHistory");

            migrationBuilder.DropTable(
                name: "Products");

            migrationBuilder.DropTable(
                name: "LabelTemplates");
        }
    }
}
