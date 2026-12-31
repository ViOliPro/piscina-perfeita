namespace PiscinaPerfeita.Api.Dtos.Request
{
    // Qual dos dois campos vale é decisão do backend, conforme a conta tenha ou
    // não senha gravada (ver UsuarioService.ExcluirMinhaConta).
    public class ExcluirMinhaContaRequestDto
    {
        public string? Senha { get; set; }
        public string? Confirmacao { get; set; }
    }
}
