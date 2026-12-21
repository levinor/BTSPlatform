using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BTSPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase1AUnifiedEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Agreed for Phase 1.A: simulations created by the old engine (per-5s decisions, fake ML)
            // are not comparable with the new one, so they are removed and the platform starts clean.
            // Foreign keys cascade to trades, positions, signals, market data and predictions.
            migrationBuilder.Sql(@"DELETE FROM bts.trading_simulations;");

            migrationBuilder.DropTable(
                name: "predictions",
                schema: "bts");

            migrationBuilder.DropColumn(
                name: "LastBuyUtc",
                schema: "bts",
                table: "trading_simulations");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastDecisionCandleUtc",
                schema: "bts",
                table: "trading_simulations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Timeframe",
                schema: "bts",
                table: "trading_simulations",
                type: "character varying(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "4h");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Timeframe",
                schema: "bts",
                table: "trading_simulations");

            // Deleted simulations and predictions cannot be restored; Down only restores the schema.
            migrationBuilder.DropColumn(
                name: "LastDecisionCandleUtc",
                schema: "bts",
                table: "trading_simulations");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastBuyUtc",
                schema: "bts",
                table: "trading_simulations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "predictions",
                schema: "bts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingSimulationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Confidence = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    PredictedDirection = table.Column<int>(type: "integer", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_predictions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_predictions_trading_simulations_TradingSimulationId",
                        column: x => x.TradingSimulationId,
                        principalSchema: "bts",
                        principalTable: "trading_simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_predictions_Timestamp",
                schema: "bts",
                table: "predictions",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_predictions_TradingSimulationId_Timestamp",
                schema: "bts",
                table: "predictions",
                columns: new[] { "TradingSimulationId", "Timestamp" });
        }
    }
}
