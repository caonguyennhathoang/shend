using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;

partial class ShendWindow
{
    string chatPeer = "", chatListKey = "", chatThreadKey = "";
    readonly Dictionary<string, string> chatDrafts = new Dictionary<string, string>();
    Panel messenger, chatRoom, chatHeader, chatComposer;
    FlowLayoutPanel chatList, chatMessages;
    TextBox chatEditor;
    Label chatTitle, chatPresence;
    ShendButton chatSend;
    int chatLimit = 40;
    bool chatSending;

    string Draft()
    {
        string value;
        return chatDrafts.TryGetValue(chatPeer, out value) ? value : "";
    }
    string Initial(string name)
    {
        return String.IsNullOrWhiteSpace(name) ? "?" : name.Trim().Substring(0, 1).ToUpper();
    }
    string MessageStatus(string kind)
    {
        return kind == "failed"           ? T("Gửi lỗi", "Failed")
               : kind == "sending"        ? T("Đang gửi…", "Sending…")
               : kind == "pending-remote" ? T("Chờ xác nhận", "Awaiting verification")
               : kind == "delivered"      ? T("Đã nhận", "Delivered")
                                          : "";
    }
    string Clock(Dictionary<string, object> m)
    {
        try
        {
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                .AddMilliseconds(N(m, "createdAt"))
                .ToLocalTime()
                .ToString("HH:mm");
        }
        catch
        {
            return "";
        }
    }
    Label Avatar(string name, int diameter)
    {
        var a = L(Initial(name), 0, 0, diameter, diameter, UiFont(15, FontStyle.Bold), Color.White);
        a.BackColor = Color.FromArgb(54, 98, 151);
        a.TextAlign = ContentAlignment.MiddleCenter;
        a.Paint += (s, e) =>
        {
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                path.AddEllipse(0, 0, a.Width - 1, a.Height - 1);
                var old = a.Region;
                a.Region = new Region(path);
                if (old != null)
                    old.Dispose();
            }
        };
        return a;
    }
    void RenderMessenger()
    {
        if (messenger != null && messenger.IsDisposed)
        {
            messenger = null;
            chatMessages = null;
            chatEditor = null;
        }
        if (messenger == null)
        {
            messenger = new Panel { Dock = DockStyle.Fill, BackColor = paper };
            main.Controls.Add(messenger);
            messenger.BringToFront();
            chatList =
                new FlowLayoutPanel { Dock = DockStyle.Left,   Width = 228,       FlowDirection = FlowDirection.TopDown,
                                      WrapContents = false,    AutoScroll = true, BackColor = surface,
                                      Padding = new Padding(8) };
            chatRoom = new Panel { Dock = DockStyle.Fill, BackColor = paper, Padding = new Padding(16, 0, 0, 0) };
            messenger.Controls.Add(chatRoom);
            messenger.Controls.Add(chatList);
            messenger.Resize += (s, e) =>
            {
                chatList.Width = messenger.Width < 700 ? 178 : 228;
                LayoutConversation();
            };
            chatHeader = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = paper };
            chatTitle = L("", 2, 9, 350, 30, UiFont(15, FontStyle.Bold), ink);
            chatPresence = L("", 2, 41, 350, 24, UiFont(9), muted);
            chatHeader.Controls.Add(chatTitle);
            chatHeader.Controls.Add(chatPresence);
            chatMessages =
                new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
                                      WrapContents = false,  BackColor = paper, Padding = new Padding(0, 10, 0, 14) };
            chatComposer = new Panel { Dock = DockStyle.Bottom, Height = 100, BackColor = paper,
                                       Padding = new Padding(0, 10, 0, 0) };
            var inputFrame =
                new Panel { Dock = DockStyle.Fill, BackColor = surface, Padding = new Padding(14, 12, 14, 12) };
            chatEditor = new TextBox { Dock = DockStyle.Fill, Multiline = true,     BorderStyle = BorderStyle.None,
                                       BackColor = surface,   ForeColor = ink,      Font = bodyFont,
                                       MaxLength = 65536,     AcceptsReturn = true, Text = Draft() };
            chatEditor.TextChanged += (s, e) =>
            {
                chatDrafts[chatPeer] = chatEditor.Text;
                chatSend.Enabled = !chatSending && !String.IsNullOrWhiteSpace(chatEditor.Text);
            };
            chatEditor.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    await SubmitMessage();
                }
            };
            inputFrame.Controls.Add(chatEditor);
            chatSend = B(T("Gửi", "Send"), async () => await SubmitMessage(), 76);
            chatSend.Dock = DockStyle.Right;
            chatSend.Fill = Color.FromArgb(44, 101, 175);
            chatSend.Ink = Color.White;
            chatSend.Enabled = false;
            chatComposer.Controls.Add(inputFrame);
            chatComposer.Controls.Add(chatSend);
            chatRoom.Controls.Add(chatMessages);
            chatRoom.Controls.Add(chatComposer);
            chatRoom.Controls.Add(chatHeader);
            chatMessages.Resize += (s, e) => LayoutConversation();
            chatListKey = chatThreadKey = "";
        }
        var peers = Items(state, "peers");
        var messages = Items(state, "chats");
        var names = new Dictionary<string, string>();
        foreach (var p in peers)
            names[S(p, "id")] = S(p, "name");
        foreach (var m in messages)
            names[S(m, "peerId")] = S(m, "peerName");
        string listKey =
            json.Serialize(names) + json.Serialize(messages.ConvertAll(m => S(m, "id") + S(m, "status"))) + chatPeer;
        if (chatListKey != listKey)
        {
            chatListKey = listKey;
            chatList.SuspendLayout();
            while (chatList.Controls.Count > 0)
            {
                var c = chatList.Controls[0];
                chatList.Controls.RemoveAt(0);
                c.Dispose();
            }
            var caption = L(T("Hội thoại", "Chats"), 8, 0, 190, 40, UiFont(17, FontStyle.Bold), ink);
            chatList.Controls.Add(caption);
            if (names.Count == 0)
                chatList.Controls.Add(L(T("Chưa có thiết bị", "No devices yet"), 8, 0, 180, 60, bodyFont, muted));
            var ids = new List<string>(names.Keys);
            ids.Sort((a, b) =>
                     {
                         var ma = messages.FindLast(m => S(m, "peerId") == a);
                         var mb = messages.FindLast(m => S(m, "peerId") == b);
                         return (mb == null ? 0 : N(mb, "createdAt")).CompareTo(ma == null ? 0 : N(ma, "createdAt"));
                     });
            foreach (string value in ids)
            {
                string id = value, name = names[id];
                var recent = messages.FindLast(m => S(m, "peerId") == id);
                bool online = peers.Exists(p => S(p, "id") == id);
                var row = new Panel { Height = 78,
                                      BackColor = id == chatPeer ? (dark ? Color.FromArgb(42, 64, 91)
                                                                         : Color.FromArgb(224, 235, 250))
                                                                 : surface,
                                      Margin = new Padding(0, 1, 0, 4), Cursor = Cursors.Hand };
                var avatar = Avatar(name, 36);
                avatar.Location = new Point(10, 15);
                row.Controls.Add(avatar);
                var title = L(name, 56, 10, 155, 26, UiFont(10, FontStyle.Bold), ink);
                var preview =
                    L(recent == null ? (online ? T("Đang kết nối", "Online") : T("Chưa kết nối", "Offline"))
                      : S(recent, "status") == "pending" ? T("Yêu cầu trò chuyện", "Chat request")
                                                         : S(recent, "text").Replace("\r", " ").Replace("\n", " "),
                      56, 39, 155, 25, UiFont(9), muted);
                row.Controls.Add(title);
                row.Controls.Add(preview);
                row.Resize += (s, e) =>
                { title.Width = preview.Width = Math.Max(50, row.Width - 62); };
                EventHandler select = (s, e) =>
                {
                    chatPeer = id;
                    chatLimit = 40;
                    chatThreadKey = chatListKey = "";
                    chatEditor.Text = Draft();
                    RenderMessenger();
                };
                row.Click += select;
                avatar.Click += select;
                title.Click += select;
                preview.Click += select;
                chatList.Controls.Add(row);
            }
            chatList.ResumeLayout(true);
        }
        bool selected = names.ContainsKey(chatPeer);
        chatTitle.Text = selected ? names[chatPeer] : T("Tin nhắn", "Messages");
        chatPresence.Text =
            selected ? (peers.Exists(p => S(p, "id") == chatPeer) ? T("Đang kết nối", "Online")
                                                                  : T("Thiết bị chưa kết nối", "Device offline"))
                     : T("Chọn một thiết bị để trò chuyện", "Select a device to chat");
        chatComposer.Visible = selected;
        var conversation = messages.FindAll(m => S(m, "peerId") == chatPeer);
        string threadKey = chatPeer + json.Serialize(conversation) + chatLimit;
        if (threadKey != chatThreadKey)
        {
            bool bottom = chatMessages.VerticalScroll.Value + chatMessages.ClientSize.Height >=
                          chatMessages.VerticalScroll.Maximum - 50;
            int y = -chatMessages.AutoScrollPosition.Y;
            bool switching = !chatThreadKey.StartsWith(chatPeer);
            chatThreadKey = threadKey;
            chatMessages.SuspendLayout();
            while (chatMessages.Controls.Count > 0)
            {
                var c = chatMessages.Controls[0];
                chatMessages.Controls.RemoveAt(0);
                c.Dispose();
            }
            if (conversation.Count > chatLimit)
            {
                var more = B(T("Tin nhắn cũ hơn", "Older messages"),
                             () =>
                             {
                                 chatLimit += 40;
                                 chatThreadKey = "";
                                 RenderMessenger();
                             },
                             170);
                chatMessages.Controls.Add(more);
            }
            foreach (var m in conversation.GetRange(Math.Max(0, conversation.Count - chatLimit),
                                                    Math.Min(chatLimit, conversation.Count)))
                AddBubble(m);
            if (selected && conversation.Count == 0)
            {
                var empty = L(T("Gửi chữ hoặc link đến thiết bị này", "Send text or a link to this device"), 0, 0, 380,
                              90, bodyFont, muted);
                chatMessages.Controls.Add(empty);
            }
            LayoutConversation();
            chatMessages.ResumeLayout(true);
            if (bottom || switching)
                BeginInvoke((Action)(() =>
                                     {
                                         if (chatMessages != null && !chatMessages.IsDisposed)
                                             chatMessages.AutoScrollPosition =
                                                 new Point(0, chatMessages.DisplayRectangle.Height);
                                     }));
            else
                chatMessages.AutoScrollPosition = new Point(0, y);
        }
        LayoutConversation();
    }
    void AddBubble(Dictionary<string, object> message)
    {
        bool outgoing = S(message, "direction") == "out", pending = S(message, "status") == "pending";
        string text = S(message, "text");
        var row = new Panel { Margin = new Padding(0, 0, 0, 12), BackColor = paper, Tag = message };
        var bubble = new Panel { BackColor = outgoing ? Color.FromArgb(43, 96, 169) : surface,
                                 Padding = new Padding(13, 10, 13, 10) };
        bubble.Name = "bubble";
        var label = L(pending ? T("Yêu cầu trò chuyện", "Chat request")
                              : (text.Length > 2500 ? text.Substring(0, 2500) + "…" : text),
                      13, 10, 200, 30, bodyFont, outgoing ? Color.White : ink);
        label.Name = "message";
        label.AutoEllipsis = false;
        label.UseMnemonic = false;
        bubble.Controls.Add(label);
        var menu = new ContextMenuStrip();
        if (!pending)
        {
            menu.Items.Add(T("Sao chép", "Copy"), null, (s, e) => Clipboard.SetText(text));
            menu.Items.Add(
                T("Xem toàn bộ", "View full message"), null,
                (s, e) =>
                {
                    using (var dialog = Dialog(T("Tin nhắn", "Message"), 420))
                    {
                        var full =
                            new TextBox { Multiline = true,      ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                                          Dock = DockStyle.Fill, Text = text,     Font = bodyFont };
                        dialog.Controls.Add(full);
                        dialog.ShowDialog(this);
                    }
                });
            bubble.ContextMenuStrip = label.ContextMenuStrip = menu;
            label.Cursor = Cursors.Hand;
            label.Click += (s, e) => menu.Show(label, new Point(0, label.Height));
        }
        else
        {
            var approve = B(T("Đối chiếu mã", "Verify code"),
                            async () => await Run(async () =>
                                                  {
                                                      string code =
                                                          Prompt(T("Mã trên thiết bị gửi", "Code on sender"), "");
                                                      if (code != null)
                                                          await Call("chat-approve",
                                                                     new { id = S(message, "id"), pairingCode = code });
                                                  }),
                            140);
            approve.Name = "approve";
            bubble.Controls.Add(approve);
            var reject = B(T("Từ chối", "Reject"),
                           async () => await Run(async () =>
                                                 { await Call("chat-reject", new { id = S(message, "id") }); }),
                           105);
            reject.Name = "reject";
            bubble.Controls.Add(reject);
        }
        bubble.Disposed += (s, e) => menu.Dispose();
        row.Controls.Add(bubble);
        var meta = L(Clock(message) + (outgoing ? "  " + MessageStatus(S(message, "status")) : ""), 0, 0, 200, 22,
                     UiFont(8), muted);
        meta.Name = "meta";
        row.Controls.Add(meta);
        chatMessages.Controls.Add(row);
    }
    bool layingChat;
    void LayoutConversation()
    {
        if (layingChat || messenger == null)
            return;
        layingChat = true;
        try
        {
            foreach (Control c in chatList.Controls)
                c.Width = Math.Max(120, chatList.ClientSize.Width - 22);
            chatTitle.Width = chatPresence.Width = Math.Max(100, chatHeader.Width - 8);
            int width = Math.Max(140, chatMessages.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4),
                max = Math.Max(130, (int)(width * 0.8));
            foreach (Control control in chatMessages.Controls)
            {
                var row = control as Panel;
                if (row == null || !(row.Tag is Dictionary<string, object>))
                {
                    control.Width = width;
                    continue;
                }
                var m = (Dictionary<string, object>)row.Tag;
                bool outgoing = S(m, "direction") == "out", pending = S(m, "status") == "pending";
                var bubble = (Panel)row.Controls["bubble"];
                var label = (Label)bubble.Controls["message"];
                var measured = TextRenderer.MeasureText(label.Text, bodyFont, new Size(max - 28, 0),
                                                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int bw = pending ? Math.Min(width, 270) : Math.Min(max, Math.Max(70, measured.Width + 28));
                label.Width = bw - 26;
                measured = TextRenderer.MeasureText(label.Text, bodyFont, new Size(label.Width, 0),
                                                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                label.Height = Math.Max(25, measured.Height + 2);
                bubble.Size = new Size(bw, label.Height + 22 + (pending ? 50 : 0));
                bubble.Location = new Point(outgoing ? Math.Max(0, width - bw - 4) : 0, 0);
                if (pending)
                {
                    bubble.Controls["approve"].Location = new Point(8, label.Bottom + 8);
                    bubble.Controls["reject"].Location = new Point(153, label.Bottom + 8);
                }
                row.Size = new Size(width, bubble.Height + 25);
                var meta = row.Controls["meta"];
                meta.SetBounds(bubble.Left, bubble.Bottom + 2, bw, 22);
                ((Label)meta).TextAlign = outgoing ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            }
        }
        finally
        {
            layingChat = false;
        }
    }
    async Task SubmitMessage()
    {
        if (chatSending || String.IsNullOrWhiteSpace(Draft()))
            return;
        string peerId = chatPeer, message = Draft();
        chatSending = true;
        chatSend.Enabled = false;
        try
        {
            var peer = Items(state, "peers").Find(p => S(p, "id") == peerId);
            if (peer == null)
                throw new Exception(T("Thiết bị chưa kết nối", "Device offline"));
            string code = "";
            if (!Flag(peer, "trusted"))
            {
                code = Prompt(T("Mã trên thiết bị nhận", "Code on recipient"), "");
                if (code == null)
                    return;
            }
            await Call("chat", new { peerId = peerId, text = message, recipientCode = code });
            if (chatDrafts.ContainsKey(peerId) && chatDrafts[peerId] == message)
            {
                chatDrafts[peerId] = "";
                if (peerId == chatPeer)
                    chatEditor.Text = "";
            }
            await RefreshState();
        }
        catch (Exception error)
        {
            MessageBox.Show(this, error.Message, "Shend", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            chatSending = false;
            if (chatSend != null && !chatSend.IsDisposed)
                chatSend.Enabled = !String.IsNullOrWhiteSpace(Draft());
        }
    }
}
