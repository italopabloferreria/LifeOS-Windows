![LifeOS — Seu dia, no seu ritmo.](docs/assets/capa.svg)

<p align="center">
  <strong>Agenda, diário e estudos em um único caderno.</strong><br>
  Caderno offline, em português. A integração de IA é opcional.
</p>

<p align="center">
  <a href="https://github.com/italopabloferreria/LifeOS-Windows/releases/latest/download/LifeOS.exe"><img width="305" src="docs/assets/baixar.svg" alt="Baixar LifeOS.exe para Windows x64"></a>
</p>
<p align="center">
  Windows x64 · 45,3 MB · v0.8.1<br>
  <a href="#primeiros-passos">Como instalar</a> &nbsp; · &nbsp;
  <a href="#conheça-o-caderno">Conheça as telas</a> &nbsp; · &nbsp;
  <a href="#seus-dados">Privacidade e backup</a> &nbsp; · &nbsp;
  <a href="https://github.com/italopabloferreria/LifeOS-Windows/releases/latest">Versões</a>
</p>

![LifeOS aberto na página Hoje, com agenda, próxima ação e diário](docs/assets/hoje.png)

> As telas acima e abaixo usam dados fictícios. [Seu primeiro caderno começa vazio](docs/assets/vazio.png), mesmo se houver uma versão de testes no computador.

## Primeiros passos

1. Baixe **[LifeOS.exe](https://github.com/italopabloferreria/LifeOS-Windows/releases/latest/download/LifeOS.exe)** nos arquivos da [última versão](https://github.com/italopabloferreria/LifeOS-Windows/releases/latest). Não é necessário baixar o código nem instalar .NET à parte.
2. Execute o instalador, escolha a pasta e marque se quer um atalho na Área de Trabalho. Abra o **LifeOS** no Menu Iniciar.
3. Na primeira abertura, siga o [guia interativo](docs/assets/tutorial.png) clicando na área iluminada ou em **Próximo**. Para sair, pressione Esc. Depois, ele fica em **Configurações → Rever tutorial**. O guia não adiciona dados ao seu caderno.
4. Em **Hoje**, digite uma tarefa e pressione Enter. Para incluir um horário, escreva, por exemplo, `14:30 Ler um capítulo`. Você também pode deixar a hora em branco.
5. Em **Calendário**, abra uma data para planejar o dia. Para começar a estudar, vá a **Estudos** e escolha uma pasta com seus próprios PDFs.

**Windows 10/11 x64 · 0.8.1 · 45,3 MB.** Instalador ainda sem assinatura digital. Verifique a origem e confira o SHA-256 antes de executar. No PowerShell, dentro da pasta do download:

```powershell
Get-FileHash .\LifeOS.exe -Algorithm SHA256
```

SHA-256 de **0.8.1**: `6F885A7C4C44AAA385B132C9B8A8DF7A5891170AC1730F14222F9FFF1A2653F3`

## Conheça o caderno

| [Calendário](docs/assets/calendario.png) | [Estudos](docs/assets/foco.png) |
|:---|:---|
| ![Mês com páginas por data](docs/assets/calendario.png) | ![Blocos e Pomodoro](docs/assets/foco.png) |
| Alterne entre dia, semana e mês. Uma tarefa não concluída permanece pendente, sem duplicar. | Leia PDFs locais, registre questões e programe revisões. Em dias difíceis, use o modo de baixa energia. |

| [Por matéria](docs/assets/materias.png) | [Jardim](docs/assets/jardim.png) |
|:---|:---|
| ![Gráficos de acertos por matéria](docs/assets/materias.png) | ![Plantas vinculadas às áreas](docs/assets/jardim.png) |
| Compare acertos e tempo de estudo. Os trackers mostram a sequência e o humor por dia. | Acompanhe metas com plantas. Personalize as cores, a árvore e o movimento de folhas nas configurações. |

<details>
<summary><strong>Como funciona o estudo ativo?</strong></summary>

Uma pasta comum de PDFs cria uma coleção. Para usar a fila automática, a coleção precisa de uma trilha integrada com manifesto `LifeOS.trilha.json`. A fila só avança quando os blocos são feitos. Domingo fica livre. Em baixa energia, 25 minutos ou 10 questões mantêm a sequência.

Ao terminar o Pomodoro, confirme o registro. As páginas são adicionais e as questões seguem o formato **acertos / feitas**. Concluir um PDF ou registrar questões cria revisões em 1, 7 e 30 dias, passando domingo para segunda. A contagem automática de páginas pode exigir correção manual.
</details>

### Humor sem formulário

Em **Trackers**, toque na carinha do dia. O mapa anual recebe a cor automaticamente. Para consultar o ano, abra **Ano em pixels** abaixo das carinhas. As colunas são os meses e as linhas, os dias. Escolha um dia até hoje e, se quiser, troque a avaliação por uma das oito emoções da legenda. Limpar remove o registro do dia. O mapa inclui 29 de fevereiro em anos bissextos.

![Ano em pixels, data selecionada e legenda](docs/assets/ano.png)

### Projetos e assistente opcional

Em **Assistente → + Projeto**, cadastre nome, prazo e próxima ação. Os prazos aparecem em Hoje e no Calendário, separados da data planejada de cada tarefa. Isso funciona offline, **sem IA**.

| [Assistente](docs/assets/assistente.png) | [Configurar IA](docs/assets/provedor.png) |
|:---|:---|
| ![Prévia de um pedido com dados fictícios](docs/assets/assistente.png) | ![Configurar um provedor](docs/assets/provedor.png) |

1. Abra **Assistente → Escolher e configurar IA** ou **Configurações → Inteligência artificial**. Os seis cartões mostram quais serviços têm cota gratuita ou teste, quais são pagos e qual roda no próprio computador. O padrão para um novo perfil continua sendo local. Para uso local, instale [Ollama](https://ollama.com/download/windows), baixe um modelo (ex.: `ollama pull gemma3:4b`) e mantenha o Ollama aberto. Para material privado, confira que o modelo roda de fato no seu PC. O LifeOS usa a porta local 11434.
2. Para serviços externos, escolha o cartão, clique em **Obter chave no provedor**, cole a chave no LifeOS e clique em **Validar chave e modelo**. A chave fica só na sessão e é apagada ao trocar de serviço. O teste envia apenas um pedido de resposta “OK” e pode consumir cota. O provedor validado é lembrado, não a chave.
3. Escreva a pergunta e selecione os dados. **Montar prévia** não envia nada. Confira e edite o texto, inclusive nomes e datas. O aplicativo envia apenas a prévia e as instruções fixas exibidas, para o modelo escolhido, quando você solicitar. Não anexa o banco, PDFs ou outros arquivos. A IA não executa ações nem altera a agenda.
4. Diário e humor começam desmarcados. Quando selecionados, cobrem os últimos sete dias (até 600 caracteres por dia de diário). Não envie informações sensíveis ou confidenciais para serviços externos. O provedor poderá armazenar e processar o material. Não use as respostas para diagnóstico ou decisão médica.

**Serviços externos:** disponibilidade, termos e preços podem mudar. Confira seu plano antes de testar. Não há garantia de uso gratuito.

- [Google AI Studio](https://aistudio.google.com/apikey) · [preços](https://ai.google.dev/gemini-api/docs/pricing) · [termos](https://ai.google.dev/gemini-api/terms). Não envie dados pessoais ao serviço gratuito. O app bloqueia a seleção de humor e diário nesse provedor.
- [NVIDIA Build](https://build.nvidia.com/meta/llama-3_3-70b-instruct) · [acesso para testes e prototipagem](https://forums.developer.nvidia.com/t/nvidia-nim-faq/300317). Confira disponibilidade e limites para sua conta.
- [GroqCloud](https://console.groq.com/keys) · [limites de uso](https://console.groq.com/docs/rate-limits).
- [OpenAI](https://platform.openai.com/api-keys) · API paga com [cobrança separada do ChatGPT](https://help.openai.com/en/articles/9039756-billing-settings-in-chatgpt-vs-platform). O modelo sugerido é [GPT-5.4 mini](https://developers.openai.com/api/docs/models/gpt-5.4-mini). Use um modelo compatível com Chat Completions.
- [OpenCode Console](https://opencode.ai/console) · [restrições da API](https://opencode.ai/docs/console/api/inference). A modalidade gratuita do chat é exclusiva do OpenCode, não do LifeOS.

A integração foi testada com respostas simuladas, não com chaves de produção.

## Seus dados

- Seu perfil padrão fica em `%APPDATA%\LifeOS\Caderno`. O programa não importa dados de versões antigas automaticamente.
- Para retomar um caderno anterior, abra **Meus dados → Trocar de pasta** e escolha a pasta que contém `plano2027.sqlite`. Não abra duas versões na mesma base ao mesmo tempo.
- Faça um backup antes de atualizar. A desinstalação preserva seus dados. A base e os backups não são criptografados. Os PDFs continuam nos caminhos originais e não são incluídos no backup.
- Não envie bancos, diário ou arquivos pessoais ao relatar um problema.

## Para desenvolver

Aplicativo WPF nativo em C# com .NET 10 e SQLite. Para compilar no Windows, use o SDK .NET 10. Para o instalador, use também Inno Setup 6 com tradução pt-BR. A primeira compilação pode precisar do NuGet.

```powershell
dotnet run --project tests/Plano2027.Tests
dotnet run --project tests/Plano2027.UiPreview -- (Join-Path $env:TEMP ("LifeOS-QA-" + [guid]::NewGuid()))
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-installer.ps1
```

O último comando gera `release\LifeOS.exe` sem instalar nada. Para executar o app separado do perfil de uso, defina `PLANO2027_TEST_PROFILE` no processo de testes com o caminho absoluto de uma pasta vazia.
