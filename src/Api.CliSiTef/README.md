# Api.CliSiTef

API HTTP local (Windows) que expõe a integração CliSiTef (Software Express / Fiserv) usada pelo simulador `App.CliSiTef_DLL`.
Reaproveita a `Lib.CliSitef` (`TefSoftwareExpress`) e **não imprime nada**: comprovantes, QR Codes e mensagens são devolvidos no JSON.

## Requisitos

| Item | Detalhe |
|---|---|
| Runtime | ASP.NET Core 10 **x86** (`C:\Program Files (x86)\dotnet`) |
| Processo | **32 bits obrigatório**: `CliSiTef32I.dll` é x86 (o projeto já compila com `win-x86`) |
| Pasta CliSiTef | `C:\PDVCliSiTef` (configurável em `Tef:CliSiTefFolder`) com `CliSiTef32I.dll`, dependências, `CliSiTef.ini` e `Cliente.ini` |

Na inicialização, a API define a pasta CliSiTef como diretório corrente e como diretório de busca de DLLs. Por isso, os logs da lib (`Logs\`) e os arquivos `TefRetorno\*.tef` continuam sendo gravados nessa pasta, como no simulador.

## Executar

```powershell
dotnet run --project src/Api.CliSiTef            # http://127.0.0.1:5080
```

- **Swagger UI:** `http://127.0.0.1:5080/swagger`. Fica ligado em Development e é controlado por `Api:EnableSwagger`. Quando `Api:ApiKey` está configurada, use o botão **Authorize** para informar o `X-Api-Key`.
- **Documento OpenAPI:** `GET /openapi/v1.json`.
- **Exemplos prontos:** [Api.CliSiTef.http](Api.CliSiTef.http).

### Como serviço do Windows

```powershell
dotnet publish src/Api.CliSiTef -c Release -o C:\Servicos\Api.CliSiTef
sc.exe create CliSiTefApi binPath= "C:\Servicos\Api.CliSiTef\Api.CliSiTef.exe" start= auto
sc.exe start CliSiTefApi
```

> A conta do serviço precisa de permissão de escrita em `C:\PDVCliSiTef` e de acesso à porta do pinpad.

## Configuração (`appsettings.json`)

| Chave | Equivalente no App.config | Descrição |
|---|---|---|
| `Urls` | — | Padrão `http://127.0.0.1:5080`: aceita só conexões locais |
| `Api:ApiKey` | — | Quando preenchida, exige o header `X-Api-Key` em `/api/*` |
| `Api:AllowedOrigins` | — | Origens CORS, para um PDV web rodando no navegador |
| `Api:EnableSwagger` | — | Expõe o Swagger UI em `/swagger` (`false` em produção, `true` em Development) |
| `Tef:ServerIp` | `Tef_Ip` | IP do SiTef |
| `Tef:StoreId` | `Tef_Empresa` | Código da loja (8 dígitos) |
| `Tef:StoreCnpj` | `Tef_EmpresaCnpj` | CNPJ do estabelecimento |
| `Tef:TerminalId` | `Tef_Terminal` | Terminal (6 dígitos; o prefixo `IP` é adicionado automaticamente) |
| `Tef:SoftwareHouseCnpj` | `Tef_SoftwareHouseCnpj` | CNPJ da software house |
| `Tef:PinPadCheck` | `Tef_PinPadVerificar` | Verifica o pinpad e grava a mensagem padrão |
| `Tef:PinPadQrCode` | `Tef_PinPadQrCode` | `true`: QR Code no pinpad; `false`: QR Code devolvido no JSON |
| `Tef:PinPadPort` | `Tef_PinPadPorta` | Usado só para criar o `CliSiTef.ini` quando ele não existir |
| `Tef:PinPadMessage` | `Tef_PinPadMensagem` | Mensagem de repouso do pinpad |
| `Tef:SupervisorPassword` | `Tef_SenhaCodigoSupervisor` | Validada quando o SiTef pede o campo 500 |
| `Tef:ExternalCommunicationType` | `Tef_TipoComunicacaoExterna` | Vazio ou `TLSGWP` |
| `Tef:PromptTimeoutSeconds` | — | Tempo máximo para o cliente responder um prompt (0 = sem limite) |
| `Tef:Culture` | — | `pt-BR` (a lib formata e converte valores pela cultura da thread) |

## Modelo de uso

A CliSiTef é **interativa**: durante a transação ela pede menus, confirmações e valores. Por isso, toda operação é **assíncrona**:

1. `POST /api/tef/operations/{tipo}` → `202 Accepted` com o `id` da operação.
2. Consultar `GET /api/tef/operations/{id}?knownVersion={version}&waitSeconds=25` (long polling: a resposta volta assim que algo mudar).
3. Se `status = WaitingInput`, exibir `prompt` ao operador e responder em `POST /api/tef/operations/{id}/answer`.
4. Exibir `currentMessage` (mensagens do visor) e `qrCode.content` (carteira digital), quando houver.
5. Quando `status` for `Completed`, `Canceled` ou `Failed`, ler `result`.

Só existe **uma operação por vez**. Uma nova requisição durante uma operação retorna `409 Conflict`.

### Prompts

| `prompt.type` | Comando CliSiTef | `value` esperado |
|---|---|---|
| `Confirmation` | 20 | `"true"` / `"false"` |
| `Menu` | 21 | `code` de uma das `options` |
| `Text` | 30 | Texto entre `minLength` e `maxLength` (`masked: true` indica senha) |
| `Currency` | 34 | Valor, por exemplo `"10.50"` ou `"10,50"` |

Também é possível enviar `{"back": true}` para voltar ao menu anterior ou `{"cancel": true}` para interromper.
Respostas inválidas retornam `422` e mantêm o prompt aberto.

### Endpoints

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/tef/status` | Estado da inicialização e se há operação em andamento |
| POST | `/api/tef/initialize` | Reinicializa a CliSiTef |
| GET | `/api/tef/pinpad` | Verifica o pinpad |
| POST | `/api/tef/operations/sale` | Venda (CRT). `paymentType`: `Any`, `Debit`, `Credit`, `DigitalWallet` |
| POST | `/api/tef/operations/cancellation` | Cancelamento (CNC). `paymentType`: `Any`, `Debit`, `Credit`, `DigitalWallet` |
| POST | `/api/tef/operations/administrative` | Menu administrativo (ADM) |
| POST | `/api/tef/operations/activation` | Teste de ativação (ATV) |
| POST | `/api/tef/operations/mobile-recharge` | Recarga de celular (300) |
| POST | `/api/tef/operations/banking-correspondent` | Correspondente bancário (310) |
| POST | `/api/tef/operations/banking-correspondent-recharge` | Recarga via correspondente bancário (669) |
| POST | `/api/tef/operations/pending-transactions` | Lista pendências (130, ou 131 quando `documentNumber` for informado) |
| POST | `/api/tef/operations/open-field` | Captura de dado digitado no pinpad (789) |
| POST | `/api/tef/operations/pinpad-document` | CPF/CNPJ direto no pinpad (sem possibilidade de cancelar) |
| GET | `/api/tef/operations/current` | Operação em andamento (`204` quando ocioso) |
| GET | `/api/tef/operations/{id}` | Estado da operação (as últimas 50 ficam em memória) |
| POST | `/api/tef/operations/{id}/answer` | Responde o prompt atual |
| POST | `/api/tef/operations/{id}/cancel` | Solicita interrupção |
| POST | `/api/tef/pending/confirm` | Confirma as pendências de um documento |
| POST | `/api/tef/pending/undo` | Desfaz as pendências de um documento |

### Pagamento dividido (vários cartões)

Envie cada pagamento com `"confirm": false` usando o mesmo `documentNumber`. Ao final, chame `POST /api/tef/pending/confirm`.
Se algum pagamento falhar ou a venda for abortada, chame `POST /api/tef/pending/undo` para desfazer os já aprovados.

> Se a API cair entre a aprovação e a confirmação, a transação fica pendente na CliSiTef. Use `pending-transactions` para listá-la e confirme ou desfaça informando `fiscalDateTime` quando ela for de outro dia.

## Resultado

`result.transactions[]` traz os campos já interpretados (NSU, autorização, bandeira, rede, BIN, últimos dígitos etc.),
os comprovantes em linhas (`customerReceipt`, `merchantReceipt`) e todos os campos brutos em `fields`,
com os mesmos códigos do arquivo `.tef` gerado pelo simulador.

## Segurança e LGPD

- Por padrão a API escuta apenas em `127.0.0.1`. Não exponha a porta na rede sem `ApiKey` e sem HTTPS.
- A `Lib.CliSitef` grava em `C:\PDVCliSiTef\Logs` todo o buffer trocado com a CliSiTef, inclusive comprovantes e o CPF/CNPJ capturado.
  Defina uma política de retenção para esses logs e para `TefRetorno\` (dados pessoais e de pagamento).
