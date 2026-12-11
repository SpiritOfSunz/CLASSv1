using System;
using ClassV1.Input;
using ProjectM.UI;

namespace ProjectM.UI
{
    internal sealed class ClientChatSystem
    {
        public bool IsChatOpen;
        public HUDChatWindow? _ChatWindow;
    }

    internal sealed class HUDChatWindow
    {
        public bool IsChatFocused;
        public ChatField? ChatInputField;
    }

    internal sealed class ChatField { public bool isFocused; }
}

internal static class ChatFocusChecks
{
    internal static void Run()
    {
        static void Check(ClientChatSystem? chat, bool blocked, string name)
        {
            if ((ChatInputGate.BlockReason(chat) != null) != blocked) throw new Exception(name);
        }

        Check(null, true, "Chat system loading");
        var chat = new ClientChatSystem();
        Check(chat, false, "Closed chat before its first window");
        chat.IsChatOpen = true;
        Check(chat, true, "Open chat before focus can be read");
        var window = new HUDChatWindow();
        chat._ChatWindow = window;
        Check(chat, false, "Visible passive chat panel");
        var field = new ChatField();
        window.ChatInputField = field;
        foreach (bool open in new[] { false, true })
        foreach (bool windowFocus in new[] { false, true })
        foreach (bool fieldFocus in new[] { false, true })
        {
            chat.IsChatOpen = open;
            window.IsChatFocused = windowFocus;
            field.isFocused = fieldFocus;
            Check(chat, windowFocus || fieldFocus, $"Open={open}, window focus={windowFocus}, field focus={fieldFocus}");
        }
        Console.WriteLine("Passed passive chat, focused chat, focus transitions and unavailable chat checks.");
    }
}
