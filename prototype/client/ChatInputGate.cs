using ProjectM.UI;

namespace ClassV1.Input;

internal static class ChatInputGate
{
    internal static string? BlockReason(ClientChatSystem? chat)
    {
        if (chat == null) return "chat system loading";
        var window = chat._ChatWindow;
        if (window == null) return chat.IsChatOpen ? "chat focus unavailable" : null;
        if (window.IsChatFocused) return "focused chat window";
        var field = window.ChatInputField;
        return field != null && field.isFocused ? "focused chat input" : null;
    }
}
