namespace PiscinaPerfeita.Api.Helpers
{
    // Usuário autenticado, mas sem permissão para a ação. Os controllers devolvem
    // 403 (Forbidden) para esta exceção. Herda de UnauthorizedAccessException para
    // que os catches existentes continuem válidos; o catch específico precisa vir antes.
    public class PermissaoNegadaException : UnauthorizedAccessException
    {
        public PermissaoNegadaException(string message)
            : base(message) { }
    }
}
