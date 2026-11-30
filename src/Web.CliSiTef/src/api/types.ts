// Contracts of Api.CliSiTef (Models/Requests.cs, Models/Responses.cs, Models/Enums.cs).

export type OperationType =
  | 'Sale'
  | 'Cancellation'
  | 'Administrative'
  | 'Activation'
  | 'MobileRecharge'
  | 'BankingCorrespondent'
  | 'BankingCorrespondentRecharge'
  | 'PendingTransactions'
  | 'OpenField'
  | 'PinPadDocument';

export type OperationStatus = 'Queued' | 'Running' | 'WaitingInput' | 'Completed' | 'Canceled' | 'Failed';
export type PromptType = 'Confirmation' | 'Menu' | 'Text' | 'Currency';
export type SalePaymentType = 'Any' | 'Debit' | 'Credit' | 'DigitalWallet';
export type CancellationPaymentType = 'Any' | 'Debit' | 'Credit' | 'DigitalWallet';
export type PersonDocumentType = 'Cpf' | 'Cnpj';

export const FINAL_STATUSES: readonly OperationStatus[] = ['Completed', 'Canceled', 'Failed'];

export function isFinal(status: OperationStatus): boolean {
  return FINAL_STATUSES.includes(status);
}

// ---- Requests -------------------------------------------------------------

export interface SaleRequest {
  amount: number;
  documentNumber?: string;
  operator?: string;
  paymentType: SalePaymentType;
  confirm: boolean;
}

export interface CancellationRequest {
  documentNumber?: string;
  operator?: string;
  paymentType: CancellationPaymentType;
}

export interface DocumentRequest {
  documentNumber?: string;
}

export interface OpenFieldRequest {
  message: string;
  minLength: number;
  maxLength: number;
  inactivityTimeoutSeconds: number;
}

export interface PinPadDocumentRequest {
  documentType: PersonDocumentType;
}

export interface PendingFinalizeRequest {
  documentNumber: string;
  /** Local date/time "yyyy-MM-ddTHH:mm:ss". */
  fiscalDateTime?: string;
}

export interface PromptAnswerRequest {
  promptId?: number;
  value?: string;
  back?: boolean;
  cancel?: boolean;
}

// ---- Responses ------------------------------------------------------------

export interface TefStatusResponse {
  initialized: boolean;
  initializationCode?: number;
  initializationMessage?: string;
  initializedAt?: string;
  busy: boolean;
  currentOperationId?: string;
  cliSiTefFolder: string;
}

export interface TefConfigurationResponse {
  cliSiTefFolder: string;
  serverIp: string;
  storeId: string;
  storeCnpj: string;
  terminalId: string;
  softwareHouseCnpj: string;
  pinPadCheck: boolean;
  pinPadQrCode: boolean;
  pinPadPort: string;
  pinPadMessage: string;
  externalCommunicationType: string;
  promptTimeoutSeconds: number;
  createIniIfMissing: boolean;
  culture: string;
}

export interface PinPadStatusResponse {
  connected: boolean;
  code: number;
  message: string;
}

export interface MenuOption {
  code: string;
  text: string;
}

export interface TefPrompt {
  id: number;
  type: PromptType;
  command: number;
  fieldType: number;
  title?: string;
  message?: string;
  options?: MenuOption[];
  minLength: number;
  maxLength: number;
  masked: boolean;
  createdAt: string;
  expiresAt?: string;
}

export interface QrCodeInfo {
  title?: string;
  content: string;
}

export interface TefFieldValue {
  code: number;
  index: number;
  value?: string;
}

export interface TefTransactionData {
  id: string;
  documentNumber?: string;
  amount: number;
  operationHeader?: string;
  sitefNsu?: string;
  hostNsu?: string;
  authorizationCode?: string;
  transactionDate?: string;
  transactionTime?: string;
  acquirerCode?: string;
  acquirerName?: string;
  cardBrandCode?: string;
  cardBrandName?: string;
  institutionName?: string;
  paymentModality?: string;
  paymentGroup?: string;
  paymentSubgroup?: string;
  cardBin?: string;
  cardLastDigits?: string;
  nfceAcquirerCnpj?: string;
  nfceCardBrand?: string;
  nfceAuthorizationNumber?: string;
  controlCode?: string;
  customerReceipt: string[];
  merchantReceipt: string[];
  fields: TefFieldValue[];
}

export interface PendingTransaction {
  documentNumber: string;
  paymentCouponId?: number;
  /** yyyyMMdd */
  fiscalDate?: string;
  /** HHmmss */
  fiscalTime?: string;
  functionCode?: number;
  functionDescription?: string;
  amount?: number;
}

export interface TefOperationResult {
  success: boolean;
  returnCode: number;
  message: string;
  documentNumber?: string;
  pendingConfirmation: boolean;
  transactions: TefTransactionData[];
  pendingTransactions?: PendingTransaction[];
  capturedValue?: string;
}

export interface TefOperationResponse {
  id: string;
  type: OperationType;
  status: OperationStatus;
  version: number;
  createdAt: string;
  finishedAt?: string;
  documentNumber?: string;
  cancelRequested: boolean;
  currentMessage?: string;
  messages: string[];
  prompt?: TefPrompt;
  qrCode?: QrCodeInfo;
  result?: TefOperationResult;
  error?: string;
}

/** RFC 7807 problem details returned by the API on errors. */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
}
