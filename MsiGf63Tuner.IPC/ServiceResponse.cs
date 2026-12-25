using MessagePack;

namespace MsiGf63Tuner.IPC;

/// <summary>
/// Represents a list of possible responses to a <see cref="ServiceCommand"/>.
/// </summary>
public enum Response
{
    /// <summary>
    /// Fallback value if empty (zero-length) message received by client.
    /// </summary>
    Nothing,
    /// <summary>
    /// Sent when any command that doesn't return data finishes successfully.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as an <see langword="int"/>:<br/>
    /// • Command: The command that sent this response.
    /// </para>
    /// </remarks>
    Success,
    /// <summary>
    /// Sent when any command encounters an error.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as an <see langword="int"/>:<br/>
    /// • Command: The command that sent this response.
    /// </para>
    /// </remarks>
    Error,
    /// <summary>
    /// The result of a <see cref="Command.GetServiceVer"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as a <see langword="string"/>:<br/>
    /// • Revision: The current fan control service version, as a Git revision/hash.
    /// </para>
    /// </remarks>
    ServiceVer,
    /// <summary>
    /// The result of a <see cref="Command.GetFirmVer"/> command.
    /// </summary>
    /// <remarks>
    /// This response's <see cref="ServiceResponse.Value"/> field
    /// includes an <see cref="EcInfo"/> instance containing the
    /// firmware version and date.
    /// </remarks>
    FirmVer,
    /// <summary>
    /// The result of a <see cref="Command.ReadECByte"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as an <see langword="int"/> array:<br/>
    /// • Register: The EC register that was read from.<br/>
    /// • Value: The value that was stored in the EC register.
    /// </para>
    /// </remarks>
    ReadResult,
    /// <summary>
    /// The result of a <see cref="Command.GetFanSpeeds"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as an <see langword="int"/> array:<br/>
    /// • Fan: The zero-indexed fan in the loaded config that the fan speed was read from.<br/>
    /// • Temp: The speed of the fan, as a percentage.
    /// </para>
    /// </remarks>
    FanSpeeds,
    /// <summary>
    /// The result of a <see cref="Command.GetFanRPMs"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as an <see langword="int"/> array:<br/>
    /// • RPM: The RPM of up to 4 fans in the system (depending on
    /// which ones are present in the system), with a value of -1
    /// for all fans that are not present or turned off.
    /// </para>
    /// </remarks>
    FanRPMs,
    /// <summary>
    /// The result of a <see cref="Command.GetTemps"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as an <see langword="int"/> array:<br/>
    /// • Fan: The zero-indexed fan in the loaded config that the component temperature was read from.<br/>
    /// • Temp: The temperature of the component being cooled by the fan.
    /// </para>
    /// </remarks>
    Temps,
    /// <summary>
    /// The result of a <see cref="Command.GetKeyLightSupported"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as a <see langword="bool"/><br/>
    /// • Supported: <see langword="true"/> if the computer supports keyboard backlight
    /// adjustments via MSI GF63 Tuner, otherwise <see langword="false"/>.
    /// </para>
    /// </remarks>
    KeyLightSupported,
    /// <summary>
    /// The result of a <see cref="Command.GetKeyLightBright"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as a <see langword="byte"/><br/>
    /// • Brightness: The keyboard backlight brightness.
    /// </para>
    /// </remarks>
    KeyLightBright,
    /// <summary>
    /// The result of a <see cref="Command.GetKeySwapSupported"/> command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as a <see langword="bool"/><br/>
    /// • Supported: <see langword="true"/> if the computer supports Win/Fn
    /// key swap, otherwise <see langword="false"/>.
    /// </para>
    /// </remarks>
    KeySwapSupported,
    /// <summary>
    /// Sent to all connected clients when the fan control service
    /// reloads the current tuner config (CurrentConfigV2.xml).
    /// </summary>
    /// <remarks>
    /// <para>
    /// This response's <see cref="ServiceResponse.Value"/> field includes
    /// the following data as an <see langword="int"/><br/>
    /// • ClientId: The ID of the client that triggered the config reload.
    /// </para>
    /// </remarks>
    ConfLoaded,
}

/// <summary>
/// Represents a response to a <see cref="ServiceCommand"/>.
/// </summary>
[MessagePackObject]
public class ServiceResponse
{
    /// <summary>
    /// The <see cref="IPC.Response"/> to send to the service.
    /// </summary>
    [Key(0)]
    public Response Response { get; set; } = Response.Nothing;

    /// <summary>
    /// The value associated with the <see cref="IPC.Response"/>.
    /// </summary>
    [Key(1)]
    public object[] Value { get; set; }

    /// <summary>
    /// Initialises a new instance of the <see cref="ServiceResponse"/>
    /// struct with the specified message and return value.
    /// </summary>
    /// <param name="response"></param>
    /// <param name="value"></param>
    public ServiceResponse(Response response, params object[] value)
    {
        Response = response;
        Value = value;
    }
}
