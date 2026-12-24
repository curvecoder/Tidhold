namespace Tidhold.Server.Push;

/// <summary>
/// A notification for every device of one account. <see cref="Title"/> is an English text put in the account's language
/// through the <c>server.</c> keys, and so is <see cref="Body"/> when <see cref="TranslateBody"/> is set (a message's own
/// words are not). <see cref="Tag"/> makes a later notice replace an earlier one on the device and at the push service.
/// </summary>
internal sealed record PushNotice(Guid UserId, PushKinds Kind, string Title, string Body, bool TranslateBody, string Url, string Tag);
