using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Sms;

public enum SmsAdapter
{
    /// <summary>The installation sends no text messages, and nothing that needs one is offered.</summary>
    None,

    /// <summary>Writes each message into the mail box for development. A real installation refuses to start with it.</summary>
    Test,
}

/// <summary>How text messages leave the installation. Off by default.</summary>
public sealed class SmsOptions
{
    public const string Section = "Sms";

    [EnumDataType(typeof(SmsAdapter))]
    public SmsAdapter Adapter { get; set; }

    /// <summary>The most messages that one organization causes in 24 hours.</summary>
    [Range(1, int.MaxValue)]
    public int MostMessagesPerDay { get; set; } = 200;

    /// <summary>Whether pages may offer what needs a text message.</summary>
    internal bool IsOn => Adapter != SmsAdapter.None;
}
