using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BTSPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase0PortfolioAccounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CashBalance",
                schema: "bts",
                table: "trading_simulations",
                type: "numeric(18,8)",
                precision: 18,
                scale: 8,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FeesPaid",
                schema: "bts",
                table: "trading_simulations",
                type: "numeric(18,8)",
                precision: 18,
                scale: 8,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastBuyUtc",
                schema: "bts",
                table: "trading_simulations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                schema: "bts",
                table: "trading_simulations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Fee",
                schema: "bts",
                table: "trades",
                type: "numeric(18,8)",
                precision: 18,
                scale: 8,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "EntryFee",
                schema: "bts",
                table: "positions",
                type: "numeric(18,8)",
                precision: 18,
                scale: 8,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ExitFee",
                schema: "bts",
                table: "positions",
                type: "numeric(18,8)",
                precision: 18,
                scale: 8,
                nullable: false,
                defaultValue: 0m);

            // Backfill cash for existing simulations (created before cash accounting, no fees):
            // cash = initial capital + realized PnL of closed lots - cost of open lots.
            // Legacy simulations that bought beyond their capital end up with negative cash and
            // simply cannot buy again until they sell.
            // Each open lot's cost is rounded up to 8 decimals, exactly like Position.EntryNotional,
            // so the accounting identity also holds to the last decimal for legacy lots.
            migrationBuilder.Sql(
                """
                UPDATE bts.trading_simulations s
                SET "CashBalance" = s."InitialCapital"
                    + COALESCE((SELECT SUM(p."ProfitLoss") FROM bts.positions p
                                WHERE p."TradingSimulationId" = s."Id" AND p."Status" = 1), 0)
                    - COALESCE((SELECT SUM(CEIL(p."OpenPrice" * p."Amount" * 100000000) / 100000000) FROM bts.positions p
                                WHERE p."TradingSimulationId" = s."Id" AND p."Status" = 0), 0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CashBalance",
                schema: "bts",
                table: "trading_simulations");

            migrationBuilder.DropColumn(
                name: "FeesPaid",
                schema: "bts",
                table: "trading_simulations");

            migrationBuilder.DropColumn(
                name: "LastBuyUtc",
                schema: "bts",
                table: "trading_simulations");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "bts",
                table: "trading_simulations");

            migrationBuilder.DropColumn(
                name: "Fee",
                schema: "bts",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "EntryFee",
                schema: "bts",
                table: "positions");

            migrationBuilder.DropColumn(
                name: "ExitFee",
                schema: "bts",
                table: "positions");
        }
    }
}
