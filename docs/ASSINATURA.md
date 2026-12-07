# Assinatura de código

Sem assinatura, o Windows mostra "O Windows protegeu o computador" ao abrir o Zelo baixado. A assinatura prova que o arquivo saiu deste projeto e não foi alterado no caminho.

O Zelo usa a **SignPath Foundation**, que assina projetos de código aberto de graça. O fluxo de Release já está pronto: quando o token existe no repositório, os executáveis e o instalador são assinados antes de ir para a Release. Sem o token, a Release sai como antes.

## O que o dono do repositório faz (uma vez)

1. Pedir a assinatura gratuita em <https://signpath.org/apply> com o endereço do repositório. Eles conferem se o projeto é de código aberto, se tem Releases e se segue a política abaixo. A resposta costuma levar alguns dias.
2. Depois de aprovado, no painel da SignPath (<https://app.signpath.io>):
   - criar o projeto com o identificador (slug) `zelo`, ligado a este repositório;
   - criar a política de assinatura `release-signing`;
   - criar duas configurações de artefato:
     - `executaveis`: um ZIP com `completo/Zelo.exe` e `leve/Zelo.exe`, assinando os dois `.exe` (Authenticode);
     - `instalador`: um ZIP com `Zelo-*-setup.exe`, assinando o `.exe`;
   - ligar o "Trusted Build System" do GitHub ao projeto;
   - criar um usuário de CI e copiar o token de API dele.
3. No GitHub, em **Settings › Secrets and variables › Actions**:
   - em **Secrets**, criar `SIGNPATH_API_TOKEN` com o token de API;
   - em **Variables**, criar `SIGNPATH_ORGANIZATION_ID` com o ID da organização na SignPath.
4. Publicar a próxima versão normalmente (tag `vX.Y.Z`). Cada assinatura precisa ser aprovada no painel da SignPath por quem estiver listado como aprovador; o fluxo espera essa aprovação.

## Política de assinatura

Exigida pela SignPath Foundation e mostrada também no README.

- Assinatura gratuita fornecida por [SignPath.io](https://about.signpath.io), certificado da [SignPath Foundation](https://signpath.org).
- Só são assinados arquivos compilados pelo GitHub Actions a partir do código deste repositório.
- Autores e revisores: os mantenedores listados no repositório. Aprovação de cada assinatura: o dono do repositório.
- Privacidade: o Zelo não transfere nenhuma informação para outros sistemas da rede, a não ser quando a pessoa pede (procurar drivers pelo Windows Update, instalar programas pelo winget, testar a rede, procurar versão nova no GitHub e enviar feedback). Detalhes no README.
