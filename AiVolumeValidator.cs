using System;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Media;
using TigerTrade.Chart.Base;
using TigerTrade.Chart.Indicators.Common;
using TigerTrade.Dx;
using TigerTrade.Dx.Enums;

namespace TigerTrade.Chart.Indicators.Custom
{
    [DataContract(Name = "AiVolumeValidator", Namespace = "http://schemas.datacontract.org/2004/07/TigerTrade.Chart.Indicators.Custom")]
    [Indicator("AI_Block2_Volume", "AI: 2. Объем и Валидация (Fix)", true, Type = typeof(AiVolumeValidator))]
    public class AiVolumeValidator : IndicatorBase
    {
        // --- ВХОДНЫЕ ПАРАМЕТРЫ ---

        [DataMember(Name = "MinVolume"), Category("1. Фильтры Объема"), DisplayName("Мин. Объем")]
        public int MinVolume { get; set; }

        [DataMember(Name = "MinDelta"), Category("1. Фильтры Объема"), DisplayName("Мин. Дельта")]
        public int MinDelta { get; set; }

        [DataMember(Name = "MinImbalance"), Category("1. Фильтры Объема"), DisplayName("Мин. Дисбаланс (%)")]
        public decimal MinImbalance { get; set; }

        [DataMember(Name = "SafetyBufferPercent"), Category("2. Контроль Цены"), DisplayName("Защитный буфер (%)")]
        public decimal SafetyBufferPercent { get; set; }

        [DataMember(Name = "StopSignColor"), Category("3. Вид"), DisplayName("Цвет метки")]
        public XColor StopSignColor { get; set; }

        [DataMember(Name = "ValidColor"), Category("3. Вид"), DisplayName("Цвет Валидной защиты")]
        public XColor ValidColor { get; set; }

        [DataMember(Name = "InvalidColor"), Category("3. Вид"), DisplayName("Цвет Сбоя")]
        public XColor InvalidColor { get; set; }

        // Кисти
        private XPen _validPen;
        private XPen _invalidPen;
        private XBrush _dotBrush;
        private XBrush _textBrush;
        private XFont _font;

        public AiVolumeValidator()
        {
            MinVolume = 1000;
            MinDelta = 0;
            MinImbalance = 0;
            SafetyBufferPercent = 0.05m;

            StopSignColor = Colors.Yellow;
            ValidColor = Colors.LimeGreen;
            InvalidColor = Colors.Red;

            _textBrush = new XBrush(Colors.White);
            _font = new XFont("Arial", 10);
        }

        protected override void Execute() { }

        public override void Render(DxVisualQueue visual)
        {
            // Инициализация кистей
            _validPen = new XPen(new XBrush(ValidColor), 3);
            _invalidPen = new XPen(new XBrush(InvalidColor), 1, XDashStyle.Dot);
            _dotBrush = new XBrush(StopSignColor);
            _textBrush = new XBrush(Colors.White);

            // --- ОТЛАДКА (В левом верхнем углу) ---
            if (DataProvider.Count > 0)
            {
                var lastIdx = DataProvider.Count - 1;
                var lastCl = DataProvider.GetCluster(lastIdx);
                // Проверяем, видит ли скрипт объем вообще
                string info = $"AI DEBUG | LastVol: {lastCl.Volume} | MinVol: {MinVolume}";
                visual.DrawString(info, _font, _textBrush, new Rect(Canvas.Rect.Left + 5, Canvas.Rect.Top + 20, 300, 50));
            }

            // --- ОСНОВНОЙ ЦИКЛ (ИСПРАВЛЕННЫЙ по образцу Volume.cs) ---
            // Пробегаем по пикселям Canvas.Count, а не по индексам DataProvider
            for (var i = 0; i < Canvas.Count; i++)
            {
                // Получаем реальный индекс данных для этой позиции экрана
                var index = Canvas.GetIndex(i);

                // Защита от выхода за границы
                if (index < 0 || index >= DataProvider.Count) continue;

                var cluster = DataProvider.GetCluster(index);
                if (cluster == null) continue;

                // 1. ДАННЫЕ (Используем decimal для надежности)
                decimal vol = cluster.Volume;
                decimal delta = Math.Abs(cluster.Delta);
                decimal bid = cluster.Bid;
                decimal ask = cluster.Ask;

                decimal imbalance = 0;
                decimal total = bid + ask;
                if (total > 0)
                {
                    imbalance = Math.Abs(ask - bid) / total * 100m;
                }

                // 2. ФИЛЬТРЫ
                // Если условия НЕ выполнены - идем к следующему бару
                if (vol < MinVolume) continue;
                if (delta < MinDelta) continue;
                if (imbalance < MinImbalance) continue;

                // 3. ЛОГИКА
                bool isUp = cluster.IsUp; // Зеленая свеча?
                bool isDown = !isUp;

                // Координаты для рисования
                double xCurrent = Canvas.GetX(index);

                // Рисуем ЖЕЛТУЮ ТОЧКУ (Сигнал Объема)
                // Если свеча вниз - точку рисуем внизу (у Low), если вверх - вверху
                double yDot = isDown ? GetY((double)cluster.Low) : GetY((double)cluster.High);
                visual.FillEllipse(_dotBrush, new Point(xCurrent, yDot + (isDown ? 10 : -10)), 5, 5);

                // 4. ВАЛИДАЦИЯ (СЛЕДУЮЩИЙ БАР)
                // Проверяем, есть ли следующий бар в истории
                if (index + 1 < DataProvider.Count)
                {
                    var nextBar = DataProvider.GetCluster(index + 1);
                    if (nextBar != null)
                    {
                        double xNext = Canvas.GetX(index + 1); // Координата следующего бара
                        decimal guardLevel = 0;
                        bool isValidStop = false;

                        if (isDown)
                        {
                            // Падение -> Защищаем LOW
                            decimal buffer = (decimal)cluster.Low * (SafetyBufferPercent / 100m);
                            guardLevel = (decimal)cluster.Low - buffer;

                            // Валидно, если след. бар закрылся ВЫШЕ уровня защиты
                            if ((decimal)nextBar.Close >= guardLevel) isValidStop = true;
                        }
                        else
                        {
                            // Рост -> Защищаем HIGH
                            decimal buffer = (decimal)cluster.High * (SafetyBufferPercent / 100m);
                            guardLevel = (decimal)cluster.High + buffer;

                            // Валидно, если след. бар закрылся НИЖЕ уровня защиты
                            if ((decimal)nextBar.Close <= guardLevel) isValidStop = true;
                        }

                        double yGuard = GetY((double)guardLevel);

                        // Рисуем линию к следующему бару
                        if (isValidStop)
                            visual.DrawLine(_validPen, new Point(xCurrent, yGuard), new Point(xNext, yGuard));
                        else
                            visual.DrawLine(_invalidPen, new Point(xCurrent, yGuard), new Point(xNext, yGuard));
                    }
                }
            }
        }
    }
}