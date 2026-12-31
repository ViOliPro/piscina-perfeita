using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using PiscinaPerfeita.Api.Dtos.Response;

namespace PiscinaPerfeita.Api.Models
{
    [Table("Usuarios", Schema = "piscina-perfeita")]
    public partial class Usuario
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Key]
        public Guid Id { get; set; }

        public Guid? LocalId { get; set; } = null;

        public Guid? UltimoLocalId { get; set; } = null;

        public string Nome { get; set; } = null!;

        [Column("Email")]
        public string? Email { get; set; }

        // Não é mais pedido em nenhum cadastro. A coluna guarda só o que contas
        // antigas informaram, até a conta ser desativada.
        public string? Cpf { get; set; }

        public string? SenhaHash { get; set; }

        public Role Role { get; set; }

        public bool LoginGoogle { get; set; } = false;

        // Campo para invalidar tokens antigos
        public string SecurityStamp { get; set; } = Guid.NewGuid().ToString();

        // Registro de aceite dos Termos de Uso/Política de Privacidade no
        // momento do cadastro — versão do documento aceito e quando, para
        // efeito de comprovação (LGPD).
        public string? TermosAceitosVersao { get; set; }
        public DateTimeOffset? TermosAceitosEm { get; set; }

        // Conta desativada: nome, e-mail e CPF são anonimizados, mas a linha
        // fica, porque piscinas, análises, estoques, aplicações e movimentações
        // apontam para ela. Não há filtro global por este campo: como a
        // navegação para Usuario é obrigatória, o filtro esconderia esse
        // histórico. Quem busca usuário precisa filtrar (ver UsuarioRepository).
        public DateTimeOffset? ExcluidoEm { get; set; }

        [Column("CreatedAt")]
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public virtual ICollection<Piscina> Piscinas { get; set; } = [];

        // Vínculos reais de tenant (multi-Local). O par (LocalId/Local) acima
        // é legado/onboarding (ver UltimoLocalId e o fluxo de PrimeiroLocal);
        // quem manda no pertencimento a um tenant é sempre UsuariosLocais.
        public virtual ICollection<UsuarioLocal> UsuariosLocais { get; set; } = [];

        [ForeignKey(nameof(LocalId))]
        public virtual Local Local { get; set; } = null!;
    }
}
