namespace PiscinaPerfeita.Api.Helpers
{
    // A senha da conta de demonstração é pública (README): sem proteção, qualquer
    // visitante poderia excluí-la ou tomar posse dela. Configuração vazia não
    // protege nenhuma conta, nem casa com conta sem e-mail.
    public static class ContaDemonstracao
    {
        public static bool EhContaDemonstracao(this IConfiguration config, string? email)
        {
            var emailDemonstracao = config["ContaDemonstracao:Email"];

            return !string.IsNullOrWhiteSpace(emailDemonstracao)
                && string.Equals(
                    email?.Trim(),
                    emailDemonstracao.Trim(),
                    StringComparison.OrdinalIgnoreCase
                );
        }
    }
}
