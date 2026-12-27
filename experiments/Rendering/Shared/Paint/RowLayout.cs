using System.Globalization;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab;

// 两个绘制后端使用同一份布局。TText 由各自的文字排版引擎生成，实测宽高决定卡片和换行。
public abstract class RowLayout<TText> where TText : class
{
    private readonly List<(TText Text, double X, double Y)> _labels = new(8);
    private readonly List<(RowTone Fill, double X, double Y, double Width, double Height, double Radius)> _boxes =
        new(5);
    private LiveMessage? _message;
    private double _width;
    private TText? _sender;
    private TText? _wealth;
    private TText? _medalName;
    private TText? _medalLevel;
    private TText? _count;
    private TText? _price;
    private TText? _tag;
    private TText? _body;

    protected List<(TText Text, double X, double Y)> Labels => _labels;
    protected List<(RowTone Fill, double X, double Y, double Width, double Height, double Radius)> Boxes => _boxes;
    private double Height { get; set; }

    protected abstract TText Create(string text, RowTone color, int weight, double size);
    protected abstract void SetSpan(TText label, int start, int length, RowTone color, int weight, double size);
    protected abstract (double Width, double Height) Measure(TText label, double maxWidth);

    public void Clear()
    {
        _message = null;
        _sender = _wealth = _medalName = _medalLevel = null;
        _count = _price = _tag = _body = null;
        ResetGeometry();
    }

    private void ResetGeometry()
    {
        _labels.Clear();
        _boxes.Clear();
        Height = 0;
    }

    public double Arrange(LiveMessage? message, double width)
    {
        if (!ReferenceEquals(_message, message))
        {
            Clear();
            _message = message;
        }
        else if (width == _width)
        {
            return Height;
        }
        else
        {
            // 缩放时复用当前消息的文本和字体设置，只重算位置和折行。
            ResetGeometry();
        }

        _width = width;
        if (message != null && width > 0)
        {
            Height = message.Kind switch
            {
                MessageKind.SuperChat => SuperChat(message, width),
                MessageKind.Gift => Gift(message, width),
                _ => 6 + SenderLine(message, 2, 3, Math.Max(1, width - 7))
            };
        }

        return Height;
    }

    private double Gift(LiveMessage message, double width)
    {
        double inner = Math.Max(1, width - 19);
        TText count = _count ??= Create($"× {message.Count}", RowTone.Mint, 600, 14);
        TText amount = _price ??= Create($"¥ {message.Price:0.###}", RowTone.Ink, 600, 14);
        (double countWidth, double height) = Measure(count, inner);
        (double amountWidth, _) = Measure(amount, inner);
        double right = 8 + inner;
        double left = right - amountWidth - 7 - countWidth;
        bool below = inner < 200;
        double available = below ? inner : left - 8 - 6;
        double senderHeight = SenderLine(message, 8, 9, Math.Max(1, available));
        double top = below ? 9 + senderHeight : 9;
        _labels.Add((count, left, top));
        _labels.Add((amount, right - amountWidth, top));
        double content = below ? height + senderHeight : Math.Max(height, senderHeight);
        _boxes.Insert(0, (RowTone.AccentPanel, 0, 3, Math.Max(0, width - 3), content + 12, 8));
        return content + 18;
    }

    private double SuperChat(LiveMessage message, double width)
    {
        double inner = Math.Max(1, width - 25);
        TText tag = _tag ??= Create("SC", RowTone.OnGold, 700, 11);
        TText price = _price ??= Create($"¥ {message.Price:0.##}", RowTone.Gold, 600, 14);
        (double tagWidth, double tagHeight) = Measure(tag, inner);
        (double priceWidth, double priceHeight) = Measure(price, inner);
        double firstHeight = Math.Max(priceHeight, tagHeight + 2);
        double y = 11 + (firstHeight - tagHeight) / 2;
        _boxes.Add((RowTone.Gold, 11, y - 1, tagWidth + 10, tagHeight + 2, 4));
        _labels.Add((tag, 16, y));
        _labels.Add((price, 11 + inner - priceWidth, 11));
        double senderSpace = inner - tagWidth - 22 - priceWidth;
        double sender = SenderLine(message, 11, 11, inner, senderSpace, tagWidth + 16, firstHeight + 3);
        double header = Math.Max(sender, firstHeight) + 4;
        TText body = _body ??= Create(message.Text, RowTone.Ink, 400, 14);
        (_, double bodyHeight) = Measure(body, inner);
        _labels.Add((body, 11, 11 + header));
        double card = header + bodyHeight + 16;
        _boxes.Insert(0, (RowTone.GoldPanel, 0, 3, Math.Max(0, width - 3), card, 9));
        return card + 6;
    }

    private double SenderLine(
        LiveMessage message,
        double x,
        double y,
        double width,
        double inlineSpace = double.PositiveInfinity,
        double inlineOffset = 0,
        double nextLine = 0)
    {
        int labelStart = _labels.Count;
        int boxStart = _boxes.Count;
        double indent = 0;
        if (message.WealthLevel > 0)
        {
            indent += Wealth(message.WealthLevel, x, y);
        }
        if (message.Medal != null)
        {
            indent += Medal(message.Medal, x + indent, y);
        }

        TText content = _sender ??= FormatSender(message, indent);
        (double length, double height) = Measure(content, width);
        double left = length <= inlineSpace ? inlineOffset : 0;
        double top = length <= inlineSpace ? 0 : nextLine;
        // 徽章高度 18，与第一行正文的中心对齐。SC 在空间不足时把整个发送者移到下一行。
        double offset = top + (Math.Min(20, height) - 18) / 2;
        for (int i = labelStart; i < _labels.Count; i++)
        {
            var label = _labels[i];
            _labels[i] = (label.Text, label.X + left, label.Y + offset);
        }
        for (int i = boxStart; i < _boxes.Count; i++)
        {
            var box = _boxes[i];
            _boxes[i] = (box.Fill, box.X + left, box.Y + offset, box.Width, box.Height, box.Radius);
        }
        _labels.Add((content, x + left, y + top));
        return top + height;
    }

    private TText FormatSender(LiveMessage message, double indent)
    {
        // 用等宽全角空白为第一行徽章留位。正文仍交给原生文字引擎断行，续行恢复整行宽度。
        int spaces = (int)Math.Ceiling(indent / 14);
        string prefix = new('　', spaces);
        string sender = prefix + message.Nickname;
        bool chat = message.Kind == MessageKind.Chat;
        string line = message.Kind switch
        {
            MessageKind.Gift => sender + "\u00a0送出\u00a0" + message.Text,
            MessageKind.SuperChat => sender,
            _ => sender + "\u00a0\u00a0" + message.Text
        };
        RowTone color = message.Kind switch
        {
            MessageKind.Gift => RowTone.Mint,
            MessageKind.SuperChat => RowTone.Gold,
            _ => RowTone.Ink
        };
        TText text = Create(line, color, chat ? 400 : 600, 14);
        if (spaces > 0)
        {
            SetSpan(text, 0, spaces, color, 400, indent / spaces);
        }
        if (chat)
        {
            SetSpan(text, spaces, message.Nickname.Length, RowTone.Muted, 600, 14);
        }
        else if (message.Kind == MessageKind.Gift)
        {
            SetSpan(text, sender.Length, 4, RowTone.Ink, 400, 14);
        }
        return text;
    }

    private double Wealth(int level, double x, double y)
    {
        TText label = _wealth ??= Create($"Lv.{level}", RowTone.Gold, 600, 11);
        (double width, double height) = Measure(label, double.PositiveInfinity);
        _boxes.Add((RowTone.GoldPanel, x, y, width + 10, 18, 5));
        _labels.Add((label, x + 5, y + (18 - height) / 2));
        return width + 15;
    }

    private double Medal(FanMedal medal, double x, double y)
    {
        TText name = _medalName ??= Create(medal.Name, RowTone.MedalInk, 700, 11);
        TText level = _medalLevel ??= Create(
            medal.Level.ToString(CultureInfo.InvariantCulture), RowTone.Ink, 700, 11);
        (double nameWidth, double nameHeight) = Measure(name, double.PositiveInfinity);
        (double levelWidth, double levelHeight) = Measure(level, double.PositiveInfinity);
        double bubble = Math.Max(16, levelWidth + 8);
        double width = 13 + nameWidth + bubble;
        _boxes.Add((RowTone.MedalFill, x, y, width, 18, 9));
        _boxes.Add((RowTone.MedalLevel, x + nameWidth + 11, y + 2, bubble, 14, 7));
        _labels.Add((name, x + 7, y + (18 - nameHeight) / 2));
        _labels.Add((level, x + nameWidth + 11 + (bubble - levelWidth) / 2, y + (18 - levelHeight) / 2));
        return width + 5;
    }
}
