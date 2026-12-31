using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PiscinaPerfeita.Api.Migrations
{
    /// <inheritdoc />
    public partial class ExclusaoLogicaUsuario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_analises_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Analises");

            migrationBuilder.DropForeignKey(
                name: "fk_aplicacoesproduto_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "AplicacoesProduto");

            migrationBuilder.DropForeignKey(
                name: "fk_estoques_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Estoques");

            migrationBuilder.DropForeignKey(
                name: "fk_movimentacoes_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Movimentacoes");

            migrationBuilder.DropForeignKey(
                name: "fk_piscinas_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Piscinas");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "excluidoem",
                schema: "piscina-perfeita",
                table: "Usuarios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "fk_analises_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Analises",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_aplicacoesproduto_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "AplicacoesProduto",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_estoques_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Estoques",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_movimentacoes_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Movimentacoes",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_piscinas_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Piscinas",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_analises_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Analises");

            migrationBuilder.DropForeignKey(
                name: "fk_aplicacoesproduto_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "AplicacoesProduto");

            migrationBuilder.DropForeignKey(
                name: "fk_estoques_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Estoques");

            migrationBuilder.DropForeignKey(
                name: "fk_movimentacoes_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Movimentacoes");

            migrationBuilder.DropForeignKey(
                name: "fk_piscinas_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Piscinas");

            migrationBuilder.DropColumn(
                name: "excluidoem",
                schema: "piscina-perfeita",
                table: "Usuarios");

            migrationBuilder.AddForeignKey(
                name: "fk_analises_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Analises",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_aplicacoesproduto_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "AplicacoesProduto",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_estoques_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Estoques",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_movimentacoes_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Movimentacoes",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_piscinas_usuarios_usuarioid",
                schema: "piscina-perfeita",
                table: "Piscinas",
                column: "usuarioid",
                principalSchema: "piscina-perfeita",
                principalTable: "Usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
