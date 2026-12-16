namespace Mark2;

// The layout was read but cannot be used for recognition.
// The message is the key of the localized string that explains the reason.
public class InvalidLayoutException(string messageKey) : Exception(messageKey);
