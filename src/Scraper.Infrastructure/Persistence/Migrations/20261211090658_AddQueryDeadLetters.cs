using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// P17 part 1: dead letters of query jobs (query-time embedding, request-reply). A query entry has the job's id (unique,
    /// its natural key) and the question, and no task, version, site or URL, so <c>site_id</c> and <c>url</c> become
    /// nullable; the CHECK keeps them required for crawl and index entries.
    /// </summary>
    public partial class AddQueryDeadLetters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_dead_letter_entries_kind",
                table: "dead_letter_entries");

            migrationBuilder.AlterColumn<string>(
                name: "url",
                table: "dead_letter_entries",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2048)",
                oldMaxLength: 2048);

            migrationBuilder.AlterColumn<string>(
                name: "site_id",
                table: "dead_letter_entries",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);

            migrationBuilder.AddColumn<Guid>(
                name: "query_id",
                table: "dead_letter_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "query_text",
                table: "dead_letter_entries",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_dead_letter_entries_query_id",
                table: "dead_letter_entries",
                column: "query_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_dead_letter_entries_kind",
                table: "dead_letter_entries",
                sql: "(kind = 'Crawl' AND crawl_task_id IS NOT NULL AND document_version_id IS NULL AND query_id IS NULL AND site_id IS NOT NULL AND url IS NOT NULL) OR (kind = 'Index' AND document_version_id IS NOT NULL AND crawl_task_id IS NULL AND query_id IS NULL AND site_id IS NOT NULL AND url IS NOT NULL) OR (kind = 'Query' AND query_id IS NOT NULL AND query_text IS NOT NULL AND crawl_task_id IS NULL AND document_version_id IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Query entries have no site or URL, so they can't survive the NOT NULL below (a development rollback only).
            migrationBuilder.Sql("DELETE FROM dead_letter_entries WHERE kind = 'Query';");

            migrationBuilder.DropIndex(
                name: "ix_dead_letter_entries_query_id",
                table: "dead_letter_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dead_letter_entries_kind",
                table: "dead_letter_entries");

            migrationBuilder.DropColumn(
                name: "query_id",
                table: "dead_letter_entries");

            migrationBuilder.DropColumn(
                name: "query_text",
                table: "dead_letter_entries");

            migrationBuilder.AlterColumn<string>(
                name: "url",
                table: "dead_letter_entries",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(2048)",
                oldMaxLength: 2048,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "site_id",
                table: "dead_letter_entries",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_dead_letter_entries_kind",
                table: "dead_letter_entries",
                sql: "(kind = 'Crawl' AND crawl_task_id IS NOT NULL AND document_version_id IS NULL) OR (kind = 'Index' AND document_version_id IS NOT NULL AND crawl_task_id IS NULL)");
        }
    }
}
