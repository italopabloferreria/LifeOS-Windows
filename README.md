![LifeOS — Seu dia, no seu ritmo.](docs/assets/capa.svg)

<p align="center">
  <strong>Agenda, diário e estudos em um único caderno.</strong><br>
  Em português, sem conta e sem depender da internet.
</p>

<p align="center">
  <a href="https://github.com/italopabloferreria/LifeOS-Windows/releases/latest/download/LifeOS.exe"><img width="305" src="docs/assets/baixar.svg" alt="Baixar LifeOS.exe para Windows x64"></a>
</p>
<p align="center">
  Windows x64 · 45,3 MB · v0.7.2<br>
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
3. Na primeira abertura, siga o [tutorial de quatro passos](docs/assets/tutorial.png) ou clique em **Pular tutorial**. Depois, ele fica em **Configurações → Rever tutorial**. O guia não adiciona dados ao seu caderno.
4. Em **Hoje**, digite uma tarefa e pressione Enter. Para incluir um horário, escreva, por exemplo, `14:30 Ler um capítulo`. Você também pode deixar a hora em branco.
5. Em **Calendário**, abra uma data para planejar o dia. Para começar a estudar, vá a **Estudos** e escolha uma pasta com seus próprios PDFs.

**Windows 10/11 x64 · 0.7.2 · 45,3 MB.** Instalador ainda sem assinatura digital. Verifique a origem e confira o SHA-256 antes de executar. No PowerShell, dentro da pasta do download:

```powershell
Get-FileHash .\LifeOS.exe -Algorithm SHA256
```

SHA-256 de **0.7.2**: `6DA5826EE494AB7B3DBE491ACFC74FC08676B5089A61E5DB65320BA65A2C997B`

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
