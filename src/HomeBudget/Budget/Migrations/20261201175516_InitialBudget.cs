using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HomeBudget.Budget.Migrations;

/// <inheritdoc />
public partial class _20261201175516_InitialBudget : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Categories",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                NameKey = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Entries",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                AmountCents = table.Column<long>(type: "INTEGER", nullable: false),
                Description = table.Column<string>(type: "TEXT", nullable: false),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: false),
                BookedOn = table.Column<DateOnly>(type: "TEXT", nullable: false),
                ScheduledFor = table.Column<DateOnly>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Entries", x => x.Id);
                table.ForeignKey(
                    name: "FK_Entries_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Plans",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                AmountCents = table.Column<long>(type: "INTEGER", nullable: false),
                Description = table.Column<string>(type: "TEXT", nullable: false),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: false),
                DayOfMonth = table.Column<int>(type: "INTEGER", nullable: false),
                NextDue = table.Column<DateOnly>(type: "TEXT", nullable: false),
                LastBookedMonth = table.Column<DateOnly>(type: "TEXT", nullable: true),
                Active = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Plans", x => x.Id);
                table.ForeignKey(
                    name: "FK_Plans_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Executions",
            columns: table => new
            {
                PlanId = table.Column<int>(type: "INTEGER", nullable: false),
                Month = table.Column<DateOnly>(type: "TEXT", nullable: false),
                BookedOn = table.Column<DateOnly>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Executions", x => new { x.PlanId, x.Month });
                table.ForeignKey(
                    name: "FK_Executions_Plans_PlanId",
                    column: x => x.PlanId,
                    principalTable: "Plans",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "Categories",
            columns: new[] { "Id", "Kind", "Name", "NameKey" },
            values: new object[,]
            {
                { 1, 0, "Plaća", "PLAĆA" },
                { 2, 0, "Honorar", "HONORAR" },
                { 3, 0, "Pokloni", "POKLONI" },
                { 4, 0, "Ostali prihodi", "OSTALI PRIHODI" },
                { 5, 1, "Hrana", "HRANA" },
                { 6, 1, "Stanovanje", "STANOVANJE" },
                { 7, 1, "Režije", "REŽIJE" },
                { 8, 1, "Prijevoz", "PRIJEVOZ" },
                { 9, 1, "Zdravlje", "ZDRAVLJE" },
                { 10, 1, "Slobodno vrijeme", "SLOBODNO VRIJEME" },
                { 11, 1, "Ostali rashodi", "OSTALI RASHODI" }
            });

        migrationBuilder.CreateIndex(
            name: "IX_Categories_Kind_NameKey",
            table: "Categories",
            columns: new[] { "Kind", "NameKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Entries_BookedOn_Id",
            table: "Entries",
            columns: new[] { "BookedOn", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_Entries_CategoryId",
            table: "Entries",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Plans_Active_NextDue",
            table: "Plans",
            columns: new[] { "Active", "NextDue" });

        migrationBuilder.CreateIndex(
            name: "IX_Plans_CategoryId",
            table: "Plans",
            column: "CategoryId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Entries");

        migrationBuilder.DropTable(
            name: "Executions");

        migrationBuilder.DropTable(
            name: "Plans");

        migrationBuilder.DropTable(
            name: "Categories");
    }
}
