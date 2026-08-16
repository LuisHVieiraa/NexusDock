# NexusDock 1.1.0 — Velopack Installer + Auto Update

NexusDock agora está preparado para ser distribuído com **Velopack 1.2.0**.

## O que esta versão adiciona

- instalador `Setup.exe` gerado pelo Velopack;
- atualização automática via GitHub Releases;
- verificação silenciosa ao iniciar;
- aviso no System Tray quando existe versão nova;
- nova aba **Atualizações** nas Configurações;
- botão **Verificar agora**;
- download com progresso;
- **Atualizar e reiniciar**;
- canal inicial: `Stable`;
- GitHub Actions opcional para publicar releases automaticamente.

## Importante: primeira instalação

A versão 1.0.1 anterior era um executável publicado manualmente, sem gerenciamento do
Velopack. Portanto, **1.1.0 será a primeira instalação gerenciada pelo Velopack**.

Execute o Setup da 1.1.0 uma vez. A partir daí, 1.1.1, 1.2.0, 2.0.0 etc. podem atualizar
automaticamente.

As docks/configurações continuam em `%APPDATA%\NexusDock`, fora da pasta do programa.

## Criar apenas o instalador local

```powershell
cd C:\NexusDock
.\build-installer-local.ps1 -RepoUrl "https://github.com/SEU_USUARIO/NexusDock" -Version "1.1.0"
```

O Velopack criará os artefatos em:

```text
C:\NexusDock\Releases
```

## Criar release para GitHub

```powershell
.\release-github.ps1 `
  -RepoUrl "https://github.com/SEU_USUARIO/NexusDock" `
  -Version "1.1.0"
```

O script mostra no final o comando de `vpk upload github`.

### Repositório público recomendado

Para um aplicativo distribuído publicamente, o caminho mais simples é um repositório
GitHub público para os Releases. O NexusDock não inclui tokens de GitHub no executável.

## Publicação automática com GitHub Actions

O projeto inclui:

```text
.github\workflows\release.yml
```

Quando estiver no GitHub, você pode:

- criar uma tag `v1.2.0`; ou
- executar o workflow manualmente informando `1.2.0`.

O workflow publica o programa, gera o Setup/pacotes Velopack e cria a GitHub Release.

## Como o aplicativo encontra o GitHub

Durante o build do instalador, o script cria:

```text
update-source.txt
```

dentro do pacote. Esse arquivo contém somente a URL pública do repositório, por exemplo:

```text
https://github.com/SEU_USUARIO/NexusDock
```

Assim não precisamos hardcodar seu usuário do GitHub no código-fonte.

## Desenvolvimento

`dotnet run` continua funcionando. Nesse modo, a aba Atualizações informará que o
aplicativo ainda não é uma instalação gerenciada pelo Velopack. Isso é esperado.

## Versão

**NexusDock 1.1.0**

Criado por **Luis Vieira**.


## V1.1.1 — Installer build fix

Correções:
- adicionado `CheckForUpdatesOnStartupAsync()` que era chamado no `Shown` mas não estava presente;
- scripts de build agora criam explicitamente `publish\velopack` e `Releases`;
- se `dotnet publish` falhar, o script para imediatamente em vez de tentar gravar
  `update-source.txt` em uma pasta que não existe.


## V1.1.2 — teste real do Auto Update

Esta versão existe para validar o ciclo completo de atualização:

1. NexusDock 1.1.1 instalado via Velopack;
2. publicação da 1.1.2 no GitHub Releases;
3. detecção pela aba Atualizações;
4. download dentro do NexusDock;
5. Atualizar e reiniciar;
6. confirmação visual da versão 1.1.2 e Canal Stable;
7. preservação das docks/configurações em `%APPDATA%\NexusDock`.

Não instale o Setup da 1.1.2 manualmente na máquina usada para o teste.


## V1.1.3 — GitHub Actions release test

Esta versão é o primeiro teste de publicação 100% automatizada pelo GitHub Actions.

Validação esperada:
1. commit/push da 1.1.3;
2. execução de `Release NexusDock` no GitHub Actions;
3. build Release win-x64 no runner do GitHub;
4. download da release anterior 1.1.2;
5. geração de pacote/delta/Setup via Velopack;
6. publicação automática da tag/release `v1.1.3`;
7. NexusDock 1.1.2 detecta e atualiza para 1.1.3.

A tela Sobre inclui o marcador visual `Release automatizada`.
