namespace Api.CliSiTef.Configuration;

/// <summary>
/// CliSiTef settings (equivalent to the appSettings of the WinForms sample App.config).
/// </summary>
public sealed class TefOptions
{
    public const string SectionName = "Tef";

    /// <summary>Folder containing CliSiTef32I.dll, its dependencies, CliSiTef.ini and Cliente.ini.</summary>
    public string CliSiTefFolder { get; set; } = @"C:\PDVCliSiTef";

    /// <summary>IP of the SiTef server (Tef_Ip).</summary>
    public string ServerIp { get; set; } = "127.0.0.1";

    /// <summary>SiTef store code, 8 digits (Tef_Empresa).</summary>
    public string StoreId { get; set; } = "00000000";

    /// <summary>CNPJ of the merchant using TEF (Tef_EmpresaCnpj).</summary>
    public string StoreCnpj { get; set; } = string.Empty;

    /// <summary>Terminal number, 6 digits with leading zeros (Tef_Terminal). "IP" is prefixed automatically.</summary>
    public string TerminalId { get; set; } = "000001";

    /// <summary>CNPJ of the software house homologated on SiTef (Tef_SoftwareHouseCnpj).</summary>
    public string SoftwareHouseCnpj { get; set; } = string.Empty;

    /// <summary>Check pinpad presence on initialization and write the idle message (Tef_PinPadVerificar).</summary>
    public bool PinPadCheck { get; set; } = true;

    /// <summary>Show digital wallet QR code on the pinpad instead of returning it to the client (Tef_PinPadQrCode).</summary>
    public bool PinPadQrCode { get; set; }

    /// <summary>Pinpad port: AUTO_USB or serial number 01, 02... (Tef_PinPadPorta). Only used when CliSiTef.ini is created.</summary>
    public string PinPadPort { get; set; } = "AUTO_USB";

    /// <summary>Idle message displayed on the pinpad (Tef_PinPadMensagem).</summary>
    public string PinPadMessage { get; set; } = "CliSiTef API";

    /// <summary>Supervisor password/code validated when SiTef asks for field 500 (Tef_SenhaCodigoSupervisor).</summary>
    public int SupervisorPassword { get; set; } = 1234;

    /// <summary>External communication type: empty or "TLSGWP" (Tef_TipoComunicacaoExterna).</summary>
    public string ExternalCommunicationType { get; set; } = string.Empty;

    /// <summary>Seconds to wait for a client answer to a prompt before the operation is interrupted. 0 = no limit.</summary>
    public int PromptTimeoutSeconds { get; set; } = 300;

    /// <summary>Creates a default CliSiTef.ini when it does not exist (same behavior as the WinForms sample).</summary>
    public bool CreateIniIfMissing { get; set; } = true;

    /// <summary>Culture used by the TEF thread. Lib.CliSitef formats/parses amounts with the current culture.</summary>
    public string Culture { get; set; } = "pt-BR";
}
