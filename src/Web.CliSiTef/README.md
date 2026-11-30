# Web.CliSiTef

Aplicação web de **teste** (React + TypeScript + Vite) para usar os endpoints do [Api.CliSiTef](../Api.CliSiTef/README.md).
Ela simula, pelo navegador, o que o simulador WinForms `App.CliSiTef_DLL` faz.

> Ferramenta de homologação e desenvolvimento. Não é um PDV de produção.

## Requisitos

- Node.js 20 ou superior (LTS).
- Api.CliSiTef em execução (padrão `http://127.0.0.1:5080`).

## Executar

```powershell
cd src/Web.CliSiTef
npm install
npm run dev        # http://127.0.0.1:5173
```

O servidor do Vite repassa `/api`, `/openapi` e `/swagger` para a API. Por isso não é preciso configurar CORS.
Para apontar para outra API, crie um arquivo `.env.local` com:

```
VITE_API_TARGET=http://127.0.0.1:5080
```

`npm run build` faz a checagem de tipos e gera a versão estática em `dist/`. Para servir essa versão fora do Vite, configure
`Api:AllowedOrigins` na API ou publique os arquivos atrás de um proxy que repasse `/api`.

## Telas

| Aba | O que faz | Endpoints |
|---|---|---|
| Configuração e status | API Key (salva só no `sessionStorage`), status, reinicialização da CliSiTef e configuração TEF em uso (somente leitura) | `GET /status`, `POST /initialize`, `GET /configuration` |
| Pinpad | Verifica o pinpad, captura um dado digitado (campo aberto, função 789) e lê CPF/CNPJ direto no pinpad | `GET /pinpad`, `POST /operations/open-field`, `POST /operations/pinpad-document` |
| Pagamentos | Venda (CRT) por débito, crédito, carteira digital ou com escolha no fluxo; pagamento dividido em vários cartões; cancelamento (CNC) | `POST /operations/sale`, `POST /operations/cancellation`, `POST /pending/confirm`, `POST /pending/undo` |
| Pendências | Lista pendências (130/131) e confirma ou desfaz por documento, com data fiscal opcional | `POST /operations/pending-transactions`, `POST /pending/confirm`, `POST /pending/undo` |
| Outras operações | ADM, ATV, recarga de celular, correspondente bancário e recarga via correspondente | `POST /operations/...` |
| Log | Últimas 100 requisições feitas pela tela, com corpo da requisição e da resposta | — |

O **monitor da operação**, na coluna da direita, acompanha a operação em andamento com long polling
(`GET /operations/{id}?knownVersion=...&waitSeconds=25`). Ele mostra:

- a mensagem do visor;
- o prompt atual (confirmação, menu, texto/senha, valor), com as opções **Voltar** e **Cancelar operação**;
- o QR Code da carteira digital, desenhado no navegador;
- o resultado: NSU, autorização, bandeira, comprovantes em texto e campos brutos.

Ao recarregar a página, a operação que estiver em andamento na API é retomada.

### Pagamento dividido

1. Marque **Pagamento dividido** e informe o total da venda.
2. Faça cada pagamento. Todos usam o mesmo documento e são enviados com `confirm=false`.
3. Clique em **Confirmar todas** ou em **Desfazer todas**.

## Segurança e LGPD

- A API Key fica só no `sessionStorage` da aba. Não use chaves de produção nesta ferramenta.
- O log de requisições fica só na memória da página e some ao recarregar. Mesmo assim, ele mostra comprovantes,
  CPF/CNPJ capturados e dados de cartão mascarados. Não compartilhe capturas de tela com dados de clientes reais.
- Os valores digitados em prompts mascarados (senha do supervisor) aparecem como `******` no log.
