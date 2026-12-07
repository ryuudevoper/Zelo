# Segurança

O Zelo roda como administrador, então falhas de segurança são levadas a sério.

## Como informar

Não abra issue pública. Use **Security › Report a vulnerability** no GitHub ([formulário privado](https://github.com/ryuudevoper/Zelo/security/advisories/new)) com:

- a versão do Zelo e do Windows;
- o que a falha permite fazer;
- os passos para reproduzir.

A resposta inicial costuma sair em poucos dias. Depois da correção, o crédito fica na nota da versão, se você quiser.

## Versões cobertas

Só a versão mais recente recebe correções.

## O que já é feito

- Atualizações pelo próprio Zelo só são aplicadas se o arquivo baixado bater com o SHA-256 publicado na Release.
- Ajustes guardam o valor original e podem ser desfeitos; a primeira otimização cria um ponto de restauração.
- O app não guarda tokens nem senhas. O feedback passa pelo servidor do projeto, que é quem fala com o Discord.
