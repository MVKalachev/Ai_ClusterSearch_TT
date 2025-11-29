using System;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Media;
using TigerTrade.Chart.Base;
using TigerTrade.Chart.Indicators.Common;
using TigerTrade.Dx;

namespace TigerTrade.Chart.Indicators.Custom
{
    // Здесь тоже можно поменять название, которое будет в списке индикаторов
    [DataContract(Name = "AiContextZone", Namespace = "http://schemas.datacontract.org/2004/07/TigerTrade.Chart.Indicators.Custom")]
    [Indicator("AI_Block1_Zone", "AI: 1. Контекст (Зона)", true, Type = typeof(AiContextZone))]
    public class AiContextZone : IndicatorBase
    {
        // --- НАСТРОЙКИ (ПЕРЕВЕДЕНО НА РУССКИЙ) ---

        private decimal _upperPrice;
        [DataMember(Name = "UpperPrice")]
        [Category("1. Настройки Зоны"), DisplayName("Верхняя цена")] // <-- Вот здесь меняем текст
        public decimal UpperPrice
        {
            get => _upperPrice;
            set
            {
                if (_upperPrice == value) return;
                _upperPrice = value;
                OnPropertyChanged();
            }
        }

        private decimal _lowerPrice;
        [DataMember(Name = "LowerPrice")]
        [Category("1. Настройки Зоны"), DisplayName("Нижняя цена")]
        public decimal LowerPrice
        {
            get => _lowerPrice;
            set
            {
                if (_lowerPrice == value) return;
                _lowerPrice = value;
                OnPropertyChanged();
            }
        }

        private XColor _zoneColor;
        [DataMember(Name = "ZoneColor")]
        [Category("2. Визуализация"), DisplayName("Цвет зоны")]
        public XColor ZoneColor
        {
            get => _zoneColor;
            set
            {
                if (_zoneColor == value) return;
                _zoneColor = value;
                _zoneBrush = new XBrush(_zoneColor);
                _borderPen = new XPen(new XBrush(_zoneColor), 1);
                OnPropertyChanged();
            }
        }

        private XColor _textColor;
        [DataMember(Name = "TextColor")]
        [Category("2. Визуализация"), DisplayName("Цвет текста")]
        public XColor TextColor
        {
            get => _textColor;
            set
            {
                if (_textColor == value) return;
                _textColor = value;
                _textBrush = new XBrush(_textColor);
                OnPropertyChanged();
            }
        }

        // --- ВНУТРЕННИЕ ПЕРЕМЕННЫЕ ---
        private bool _isInsideZone = false;
        private XBrush _zoneBrush;
        private XPen _borderPen;
        private XBrush _textBrush;
        private XFont _statusFont;

        public AiContextZone()
        {
            _upperPrice = 0;
            _lowerPrice = 0;

            // Оранжевый полупрозрачный
            _zoneColor = Color.FromArgb(50, 255, 165, 0);
            _textColor = Colors.White;

            _zoneBrush = new XBrush(_zoneColor);
            _borderPen = new XPen(new XBrush(_zoneColor), 1);
            _textBrush = new XBrush(_textColor);

            _statusFont = new XFont("Arial", 12);
        }

        protected override void Execute()
        {
            if (DataProvider.Count == 0) return;

            var cluster = DataProvider.GetCluster(DataProvider.Count - 1);
            if (cluster == null) return;

            var currentPrice = (decimal)cluster.Close;

            decimal maxP = Math.Max(UpperPrice, LowerPrice);
            decimal minP = Math.Min(UpperPrice, LowerPrice);

            if (maxP == 0 && minP == 0)
            {
                _isInsideZone = false;
                return;
            }

            if (currentPrice <= maxP && currentPrice >= minP)
            {
                _isInsideZone = true;
            }
            else
            {
                _isInsideZone = false;
            }
        }

        public override void Render(DxVisualQueue visual)
        {
            if (UpperPrice == 0 || LowerPrice == 0) return;

            double y1 = GetY((double)UpperPrice);
            double y2 = GetY((double)LowerPrice);
            double xStart = Canvas.Rect.Left;
            double xEnd = Canvas.Rect.Right;

            var rectZone = new Rect(new Point(xStart, y1), new Point(xEnd, y2));

            if (_zoneBrush != null) visual.FillRectangle(_zoneBrush, rectZone);
            if (_borderPen != null)
            {
                visual.DrawLine(_borderPen, new Point(xStart, y1), new Point(xEnd, y1));
                visual.DrawLine(_borderPen, new Point(xStart, y2), new Point(xEnd, y2));
            }

            // Статус на русском
            string statusText = _isInsideZone ? "СТАТУС: В ЗОНЕ (АКТИВЕН)" : "СТАТУС: ОЖИДАНИЕ";

            double textW = 250;
            double textH = 30;
            var textRect = new Rect(Canvas.Rect.Right - textW - 20, Canvas.Rect.Top + 40, textW, textH);

            visual.DrawString(statusText, _statusFont, _textBrush, textRect);

            var textRectUp = new Rect(xEnd - 150, y1 - 20, 140, 20);
            var textRectDown = new Rect(xEnd - 150, y2 + 5, 140, 20);

            visual.DrawString($"Верх: {UpperPrice}", Canvas.ChartFont, _textBrush, textRectUp);
            visual.DrawString($"Низ: {LowerPrice}", Canvas.ChartFont, _textBrush, textRectDown);
        }
    }
}