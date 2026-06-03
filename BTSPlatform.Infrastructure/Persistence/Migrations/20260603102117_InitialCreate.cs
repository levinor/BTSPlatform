using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BTSPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "bts");

            migrationBuilder.CreateTable(
                name: "trading_simulations",
                schema: "bts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InitialCapital = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    PreferredExchange = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    base_asset = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    quote_asset = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_simulations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "market_data",
                schema: "bts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingSimulationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Open = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    Close = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    High = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    Low = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    Volume = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_market_data", x => x.Id);
                    table.ForeignKey(
                        name: "FK_market_data_trading_simulations_TradingSimulationId",
                        column: x => x.TradingSimulationId,
                        principalSchema: "bts",
                        principalTable: "trading_simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "positions",
                schema: "bts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OpenPrice = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    ClosePrice = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    ProfitLoss = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    TradingSimulationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_positions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_positions_trading_simulations_TradingSimulationId",
                        column: x => x.TradingSimulationId,
                        principalSchema: "bts",
                        principalTable: "trading_simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "predictions",
                schema: "bts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PredictedDirection = table.Column<int>(type: "integer", nullable: false),
                    Confidence = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    TradingSimulationId = table.Column<Guid>(type: "uuid", nullable: false)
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

            migrationBuilder.CreateTable(
                name: "signals",
                schema: "bts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TradingSimulationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_signals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_signals_trading_simulations_TradingSimulationId",
                        column: x => x.TradingSimulationId,
                        principalSchema: "bts",
                        principalTable: "trading_simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trades",
                schema: "bts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    TradingSimulationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trades", x => x.Id);
                    table.ForeignKey(
                        name: "FK_trades_trading_simulations_TradingSimulationId",
                        column: x => x.TradingSimulationId,
                        principalSchema: "bts",
                        principalTable: "trading_simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_market_data_Timestamp",
                schema: "bts",
                table: "market_data",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_market_data_TradingSimulationId_Timestamp",
                schema: "bts",
                table: "market_data",
                columns: new[] { "TradingSimulationId", "Timestamp" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_positions_Status",
                schema: "bts",
                table: "positions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_positions_TradingSimulationId",
                schema: "bts",
                table: "positions",
                column: "TradingSimulationId");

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

            migrationBuilder.CreateIndex(
                name: "IX_signals_Timestamp",
                schema: "bts",
                table: "signals",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_signals_TradingSimulationId_Timestamp",
                schema: "bts",
                table: "signals",
                columns: new[] { "TradingSimulationId", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_trades_Status",
                schema: "bts",
                table: "trades",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_trades_Timestamp",
                schema: "bts",
                table: "trades",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_trades_TradingSimulationId_Timestamp",
                schema: "bts",
                table: "trades",
                columns: new[] { "TradingSimulationId", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_trading_simulations_CreatedUtc",
                schema: "bts",
                table: "trading_simulations",
                column: "CreatedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_trading_simulations_Status",
                schema: "bts",
                table: "trading_simulations",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "market_data",
                schema: "bts");

            migrationBuilder.DropTable(
                name: "positions",
                schema: "bts");

            migrationBuilder.DropTable(
                name: "predictions",
                schema: "bts");

            migrationBuilder.DropTable(
                name: "signals",
                schema: "bts");

            migrationBuilder.DropTable(
                name: "trades",
                schema: "bts");

            migrationBuilder.DropTable(
                name: "trading_simulations",
                schema: "bts");
        }
    }
}
