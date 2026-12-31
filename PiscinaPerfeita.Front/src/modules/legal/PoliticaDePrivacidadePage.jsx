import LegalLayout, {
  h2Style,
  h3Style,
  pStyle,
  ulStyle,
  tableStyle,
  thStyle,
  tdStyle,
} from "./LegalLayout.jsx";

// Mesmo texto e mesma numeração de Docs/Politica de Privacidade.md, que é a
// fonte: altere lá e repita aqui. Ao publicar uma alteração relevante, atualize
// LegalConstants.VersaoTermosAtual (backend) e a data abaixo.
export default function PoliticaDePrivacidadePage() {
  return (
    <LegalLayout title="Política de Privacidade" updatedAt="31/12/2026">
      <h2 style={h2Style}>1. Quem somos</h2>
      <p style={pStyle}>
        O <strong>Piscina Perfeita</strong> é um sistema de gerenciamento
        para condomínios, com controle de estoque de produtos químicos e de
        limpeza e análise da qualidade da água de piscinas.
      </p>
      <p style={pStyle}>
        O serviço é operado por <strong>Vinicius Oliveira da Silva</strong>,
        com sede em Belo Horizonte, MG, Brasil (doravante &quot;nós&quot; ou
        &quot;Piscina Perfeita&quot;).
      </p>
      <p style={pStyle}>
        <strong>Contato:</strong> viniciusoliveira199619@gmail.com
      </p>
      <p style={pStyle}>
        Esta Política de Privacidade explica quais dados pessoais coletamos,
        por que coletamos, como os protegemos e quais direitos você tem
        sobre eles, em conformidade com a Lei Geral de Proteção de Dados
        (Lei nº 13.709/2018 — LGPD).
      </p>

      <h2 style={h2Style}>2. Quem pode utilizar o sistema</h2>
      <p style={pStyle}>
        O Piscina Perfeita é destinado a síndicos moradores e síndicos
        profissionais responsáveis pela administração de condomínios com
        piscina. Cada cliente (condomínio) é tratado como um
        &quot;Local&quot; dentro do sistema, com seus dados completamente
        isolados dos demais.
      </p>

      <h2 style={h2Style}>3. Quais dados pessoais coletamos</h2>
      <h3 style={h3Style}>3.1 Dados fornecidos diretamente por você</h3>
      <table style={tableStyle}>
        <thead>
          <tr>
            <th style={thStyle}>Dado</th>
            <th style={thStyle}>Finalidade</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td style={tdStyle}>Nome</td>
            <td style={tdStyle}>Identificação do usuário dentro do sistema</td>
          </tr>
          <tr>
            <td style={tdStyle}>E-mail</td>
            <td style={tdStyle}>Login, comunicação e recuperação de conta</td>
          </tr>
          <tr>
            <td style={tdStyle}>Senha</td>
            <td style={tdStyle}>
              Autenticação (armazenada sempre como hash — nunca em texto
              puro)
            </td>
          </tr>
          <tr>
            <td style={tdStyle}>
              Perfil de acesso (Administrador, Operador, Visualizador)
            </td>
            <td style={tdStyle}>Controle de permissões dentro do Local</td>
          </tr>
          <tr>
            <td style={tdStyle}>Vínculo com o Local/condomínio</td>
            <td style={tdStyle}>
              Isolamento de dados entre clientes (multi-tenant)
            </td>
          </tr>
        </tbody>
      </table>
      <p style={pStyle}>
        <strong>Login com Google (opcional):</strong> quando você entra com
        o Google, lemos o seu nome, o seu e-mail e a informação de que esse
        e-mail foi verificado. Se for o seu primeiro acesso, o nome e o
        e-mail são guardados no cadastro. Também guardamos a indicação de
        que a conta usa o login com Google. Não recebemos a sua senha do
        Google.
      </p>
      <p style={pStyle}>
        <strong>Convites:</strong> o e-mail da pessoa convidada é guardado
        no registro do convite e usado para enviar o link de cadastro. Esse
        registro continua guardado depois que o convite é usado ou expira, e
        é apagado quando a conta desse e-mail é excluída.
      </p>
      <p style={pStyle}>
        <strong>CPF:</strong> não pedimos o seu CPF. Contas antigas podem
        ter um CPF informado antes, que continua guardado até a exclusão da
        conta.
      </p>
      <h3 style={h3Style}>3.2 Dados gerados pelo uso do sistema</h3>
      <table style={tableStyle}>
        <thead>
          <tr>
            <th style={thStyle}>Dado</th>
            <th style={thStyle}>Finalidade</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td style={tdStyle}>
              Registros de análises de água (pH, cloro, alcalinidade,
              temperatura)
            </td>
            <td style={tdStyle}>
              Histórico técnico da(s) piscina(s) do condomínio
            </td>
          </tr>
          <tr>
            <td style={tdStyle}>
              Movimentações de estoque (entradas, saídas, aplicações,
              descartes, ajustes)
            </td>
            <td style={tdStyle}>Controle de inventário e rastreabilidade</td>
          </tr>
          <tr>
            <td style={tdStyle}>Registros de auditoria (ver abaixo)</td>
            <td style={tdStyle}>
              Segurança e rastreabilidade das ações no sistema
            </td>
          </tr>
        </tbody>
      </table>
      <p style={pStyle}>
        <strong>Registros de auditoria:</strong> guardamos registros das
        tentativas de login com e-mail e senha, com ou sem sucesso, e de
        ações relevantes feitas no sistema. Eles podem conter data e hora, a
        ação realizada, o usuário, o e-mail, o endereço IP e a identificação
        do navegador. O login com Google não gera registro de tentativa de
        login. Dentro do sistema, só o Administrador do Local, para os
        registros do próprio Local, e o administrador geral do serviço podem
        consultá-los.
      </p>
      <h3 style={h3Style}>3.3 O que não coletamos</h3>
      <p style={pStyle}>
        Não utilizamos cookies ou ferramentas de rastreamento para
        estatística ou marketing no momento (ex.: Google Analytics, Meta
        Pixel, Hotjar). Veja a seção 9 e a{" "}
        <a href="/politica-de-cookies">Política de Cookies</a> para mais
        detalhes, incluindo a possibilidade de uso futuro.
      </p>

      <h2 style={h2Style}>4. Base legal para o tratamento</h2>
      <p style={pStyle}>
        Tratamos seus dados pessoais com base nas seguintes hipóteses legais
        da LGPD:
      </p>
      <ul style={ulStyle}>
        <li>
          <strong>Execução de contrato</strong> (art. 7º, V): dados
          necessários para fornecer o serviço que você contratou/utiliza.
        </li>
        <li>
          <strong>Legítimo interesse</strong> (art. 7º, IX): melhorias de
          segurança, prevenção a fraudes e manutenção da integridade do
          sistema.
        </li>
      </ul>

      <h2 style={h2Style}>5. Compartilhamento de dados</h2>
      <p style={pStyle}>
        <strong>Não compartilhamos seus dados pessoais com
        terceiros</strong> (como contadores, administradoras externas ou
        empresas parceiras). Os dados de cada condomínio são acessíveis
        apenas pelos usuários vinculados àquele Local dentro do próprio
        sistema.
      </p>
      <p style={pStyle}>
        Podemos utilizar prestadores de serviço estritamente técnicos,
        necessários para operar o sistema (infraestrutura e envio de e-mail
        — ver seção 6). Esses prestadores têm acesso aos dados apenas na
        medida necessária para prestar o serviço técnico contratado, não
        para fins próprios.
      </p>

      <h2 style={h2Style}>6. Onde e como seus dados são armazenados</h2>
      <ul style={ulStyle}>
        <li>
          <strong>Hospedagem da aplicação (API e frontend):</strong> Render.
        </li>
        <li><strong>Banco de dados:</strong> PostgreSQL, hospedado na Neon.</li>
        <li>
          <strong>Envio de e-mails transacionais</strong> (ex.: redefinição
          de senha, convites): Resend.
        </li>
        <li>
          <strong>Conexão:</strong> todo o tráfego entre seu navegador e o
          sistema é criptografado via HTTPS.
        </li>
        <li>
          <strong>Senhas:</strong> armazenadas exclusivamente como hash
          (BCrypt) — nunca em texto legível, nem por nós.
        </li>
        <li>
          <strong>Autenticação:</strong> feita via token JWT, com escopo
          restrito ao Local ativo do usuário.
        </li>
      </ul>

      <h2 style={h2Style}>7. Por quanto tempo guardamos seus dados</h2>
      <p style={pStyle}>
        Mantemos seus dados enquanto sua conta estiver ativa e for
        necessário para prestar o serviço. Quando a conta é excluída (seção
        8), apagamos do cadastro o nome, o e-mail, a senha e o CPF, se
        houver, de forma irreversível. São mantidos:
      </p>
      <ul style={ulStyle}>
        <li>
          <strong>Registros operacionais</strong> (piscinas, análises de
          água, estoque, aplicações e movimentações), que fazem parte do
          histórico do condomínio e passam a aparecer como &quot;Usuário
          removido&quot;.
        </li>
        <li>
          <strong>Registros de auditoria</strong> (seção 3.2), que podem
          conter o e-mail, o endereço IP e a identificação do navegador
          usados até a exclusão, inclusive no próprio pedido feito dentro do
          sistema.
        </li>
      </ul>
      <p style={pStyle}>
        Um Administrador pode remover o acesso de uma pessoa ao condomínio
        dele. Isso não exclui a conta.
      </p>

      <h2 style={h2Style}>8. Seus direitos como titular dos dados</h2>
      <p style={pStyle}>
        Você pode, dentro do sistema ou mediante solicitação ao e-mail de
        contato:
      </p>
      <ul style={ulStyle}>
        <li>
          <strong>Excluir a sua conta</strong> e os dados pessoais do
          cadastro (a seção 7 explica o que é mantido). No sistema, use a
          opção &quot;Excluir minha conta&quot;, em &quot;Meu perfil&quot;.
          Se você for o único Administrador de um condomínio, se for o
          administrador geral do serviço ou se não tiver mais acesso a
          nenhum condomínio, a exclusão só é feita mediante solicitação por
          e-mail.
        </li>
        <li>
          <strong>Corrigir ou alterar dados</strong> incorretos ou
          desatualizados.
        </li>
      </ul>
      <p style={pStyle}>
        Esses dois direitos já contam com fluxo de atendimento no lançamento
        atual. Os demais direitos previstos na LGPD (art. 18) — como
        confirmação de tratamento, acesso aos dados, portabilidade e
        informação sobre compartilhamento — também podem ser exercidos
        mediante solicitação por e-mail, e serão atendidos manualmente até
        que existam telas de autoatendimento para isso.
      </p>

      <h2 style={h2Style}>9. Cookies</h2>
      <p style={pStyle}>
        Hoje utilizamos apenas cookies estritamente necessários para o
        funcionamento do login (sessão de autenticação). Não usamos cookies
        de estatística ou marketing no momento, mas esta política pode ser
        atualizada caso isso mude no futuro. Detalhes completos na{" "}
        <a href="/politica-de-cookies">Política de Cookies</a>.
      </p>

      <h2 style={h2Style}>10. Segurança da informação</h2>
      <p style={pStyle}>
        Adotamos medidas técnicas para proteger seus dados, incluindo:
      </p>
      <ul style={ulStyle}>
        <li>
          Isolamento de dados entre condomínios (Locais), garantido no
          backend — um cliente nunca acessa dados de outro.
        </li>
        <li>Autenticação via JWT e senhas com hash (BCrypt).</li>
        <li>Tráfego criptografado via HTTPS.</li>
        <li>
          Controle de acesso por perfil (Administrador, Operador,
          Visualizador).
        </li>
      </ul>
      <p style={pStyle}>
        Nenhum sistema é 100% imune a incidentes de segurança. Em caso de
        incidente que afete dados pessoais, comunicaremos os titulares
        afetados e a Autoridade Nacional de Proteção de Dados (ANPD),
        conforme exigido pela LGPD.
      </p>

      <h2 style={h2Style}>11. Alterações nesta política</h2>
      <p style={pStyle}>
        Podemos atualizar esta Política de Privacidade periodicamente,
        especialmente à medida que o sistema evolui (ex.: novos módulos,
        mudança no modelo de cobrança, novos dados coletados). Alterações
        relevantes serão comunicadas com antecedência razoável. A data da
        última atualização está sempre indicada no topo deste documento.
      </p>

      <h2 style={h2Style}>12. Contato</h2>
      <p style={pStyle}>
        Dúvidas, solicitações sobre seus dados ou qualquer assunto
        relacionado a esta política podem ser enviados para:
      </p>
      <p style={pStyle}><strong>viniciusoliveira199619@gmail.com</strong></p>
    </LegalLayout>
  );
}
