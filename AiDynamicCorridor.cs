//------------------------------------------------------------------------------
//
// Индикатор AiDynamicCorridor.
// Блок 3: Динамический коридор сопровождения.
// Логика:
//   - По первой "сильной" свече (объём/дельта/дисбаланс) строится коридор.
//   - Границы коридора фиксированные (по первой свече).
//   - При пробое (свеча-усилие выходит за коридор с учётом Зазора %) возможны два сценария:
//       * слабый/умеренный вынос → ждём подтверждения на N-й свече;
//       * сильный вынос (Close дальше, чем ForceShiftPercent %) → безусловно переносим коридор на свечу пробоя.
//   - Если после слабого выноса Close подтверждающей свечи остаётся за пределами коридора — истинный пробой,
//     коридор завершается на свече пробоя.
//   - Если Close возвращается внутрь — ложный пробой, коридор продолжается.
// Опционально рисуется кружок над каждой триггерной свечой (для отладки).
//
//------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Media;
using TigerTrade.Chart.Base;
using TigerTrade.Chart.Indicators.Common;
using TigerTrade.Chart.Indicators.Enums;
using TigerTrade.Dx;

namespace TigerTrade.Chart.Indicators.Custom
{
    [DataContract(Name = "AiDynamicCorridor", Namespace = "http://schemas.datacontract.org/2004/07/TigerTrade.Chart.Indicators.Custom")]
    [Indicator("AI_Block3_Corridor", "AI: 3. Динамический коридор", true, Type = typeof(AiDynamicCorridor))]
    internal sealed class AiDynamicCorridor : IndicatorBase
    {
        #region Параметры логики (фильтры усилия)

        private int _minVolume;

        /// <summary>
        /// Минимальный объём свечи для срабатывания триггера.
        /// </summary>
        [DataMember(Name = "MinVolume")]
        [Category("1. Фильтры"), DisplayName("Мин. объём")]
        public int MinVolume
        {
            get => _minVolume;
            set
            {
                if (value == _minVolume)
                    return;

                _minVolume = Math.Max(0, value);
                OnPropertyChanged();
            }
        }

        private int _minDelta;

        /// <summary>
        /// Минимальное значение |дельты| для триггера.
        /// </summary>
        [DataMember(Name = "MinDelta")]
        [Category("1. Фильтры"), DisplayName("Мин. |дельта|")]
        public int MinDelta
        {
            get => _minDelta;
            set
            {
                if (value == _minDelta)
                    return;

                _minDelta = Math.Max(0, value);
                OnPropertyChanged();
            }
        }

        private int _minImbalance;

        /// <summary>
        /// Минимальный дисбаланс Bid/Ask в процентах для триггера.
        /// </summary>
        [DataMember(Name = "MinImbalance")]
        [Category("1. Фильтры"), DisplayName("Мин. дисбаланс, %")]
        public int MinImbalance
        {
            get => _minImbalance;
            set
            {
                if (value == _minImbalance)
                    return;

                _minImbalance = Math.Max(0, value);
                OnPropertyChanged();
            }
        }

        #endregion

        #region Параметры логики коридора

        private int _confirmBars;

        /// <summary>
        /// Подтверждение пробоя (количество свечей после пробоя).
        /// 1 — смотрим закрытие следующей свечи,
        /// 2 — через две и т.д.
        /// </summary>
        [DataMember(Name = "ConfirmBars")]
        [Category("2. Логика коридора"), DisplayName("Подтверждение пробоя (свечей)")]
        public int ConfirmBars
        {
            get => _confirmBars;
            set
            {
                value = Math.Max(1, Math.Min(20, value));

                if (value == _confirmBars)
                    return;

                _confirmBars = value;
                OnPropertyChanged();
            }
        }

        private decimal _offsetPercent;

        /// <summary>
        /// Зазор от границ коридора в процентах (для определения пробоя).
        /// </summary>
        [DataMember(Name = "OffsetPercent")]
        [Category("2. Логика коридора"), DisplayName("Зазор от границ, %")]
        public decimal OffsetPercent
        {
            get => _offsetPercent;
            set
            {
                if (value == _offsetPercent)
                    return;

                _offsetPercent = Math.Max(0m, value);
                OnPropertyChanged();
            }
        }

        private decimal _forceShiftPercent;

        /// <summary>
        /// Безусловный перенос коридора, %.
        /// Если закрытие свечи пробоя дальше этой величины от коридора,
        /// старый коридор немедленно переносится на свечу пробоя (без ожидания подтверждения).
        /// 0 % — функция отключена.
        /// </summary>
        [DataMember(Name = "ForceShiftPercent")]
        [Category("2. Логика коридора"), DisplayName("Безусловный перенос коридора, %")]
        public decimal ForceShiftPercent
        {
            get => _forceShiftPercent;
            set
            {
                if (value == _forceShiftPercent)
                    return;

                _forceShiftPercent = Math.Max(0m, value);
                OnPropertyChanged();
            }
        }

        #endregion

        #region Параметры внешнего вида (линии + маркер)

        private XBrush _upperBrush;
        private XPen _upperPen;
        private XColor _upperColor;

        /// <summary>
        /// Цвет верхней границы коридора.
        /// </summary>
        [DataMember(Name = "UpperColor")]
        [Category("3. Вид"), DisplayName("Цвет верхней границы")]
        public XColor UpperColor
        {
            get => _upperColor;
            set
            {
                if (value == _upperColor)
                    return;

                _upperColor = value;
                _upperBrush = new XBrush(_upperColor);
                _upperPen = new XPen(_upperBrush, 1);

                OnPropertyChanged();
            }
        }

        private XBrush _lowerBrush;
        private XPen _lowerPen;
        private XColor _lowerColor;

        /// <summary>
        /// Цвет нижней границы коридора.
        /// </summary>
        [DataMember(Name = "LowerColor")]
        [Category("3. Вид"), DisplayName("Цвет нижней границы")]
        public XColor LowerColor
        {
            get => _lowerColor;
            set
            {
                if (value == _lowerColor)
                    return;

                _lowerColor = value;
                _lowerBrush = new XBrush(_lowerColor);
                _lowerPen = new XPen(_lowerBrush, 1);

                OnPropertyChanged();
            }
        }

        private XBrush _markerBrush;
        private XPen _markerPen;
        private XColor _markerColor;

        /// <summary>
        /// Цвет маркера триггерной свечи (кружок).
        /// </summary>
        [DataMember(Name = "MarkerColor")]
        [Category("3. Вид"), DisplayName("Цвет маркера триггера")]
        public XColor MarkerColor
        {
            get => _markerColor;
            set
            {
                if (value == _markerColor)
                    return;

                _markerColor = value;
                _markerBrush = new XBrush(_markerColor);
                _markerPen = new XPen(_markerBrush, 1);

                OnPropertyChanged();
            }
        }

        private int _markerRadius;

        /// <summary>
        /// Радиус маркера триггерной свечи в пикселях.
        /// </summary>
        [DataMember(Name = "MarkerRadius")]
        [Category("3. Вид"), DisplayName("Радиус маркера")]
        public int MarkerRadius
        {
            get => _markerRadius;
            set
            {
                value = Math.Max(2, Math.Min(10, value));

                if (value == _markerRadius)
                    return;

                _markerRadius = value;
                OnPropertyChanged();
            }
        }

        private bool _showEffortMarker;

        /// <summary>
        /// Показывать кружки над свечами-триггерами (для отладки).
        /// </summary>
        [DataMember(Name = "ShowEffortMarker")]
        [Category("3. Вид"), DisplayName("Показывать маркер триггера")]
        public bool ShowEffortMarker
        {
            get => _showEffortMarker;
            set
            {
                if (value == _showEffortMarker)
                    return;

                _showEffortMarker = value;
                OnPropertyChanged();
            }
        }

        #endregion

        #region Системные настройки индикатора

        [Browsable(false)]
        public override IndicatorCalculation Calculation => IndicatorCalculation.OnEachTick;

        [Browsable(false)]
        public override bool ShowIndicatorValues => false;

        [Browsable(false)]
        public override bool ShowIndicatorLabels => false;

        #endregion

        #region Внутреннее состояние коридора

        private bool _isActive;      // Коридор активен
        private bool _isWaiting;     // Ждём подтверждения пробоя
        private int _breakoutIndex;  // Индекс свечи пробоя (для слабого/умеренного выноса)
        private int _breakoutDir;    // Направление пробоя: 0 — нет, +1 — вверх, -1 — вниз

        private decimal _corrTop;    // Фиксированная верхняя граница коридора
        private decimal _corrBottom; // Фиксированная нижняя граница коридора

        // Последняя точка для отрисовки линий
        private bool _haveLastPoint;
        private double _lastX;
        private double _lastYTop;
        private double _lastYBottom;

        #endregion

        #region Конструктор

        public AiDynamicCorridor()
        {
            // Фильтры по умолчанию
            MinVolume = 1000;
            MinDelta = 0;
            MinImbalance = 0;

            // Логика коридора
            ConfirmBars = 1;        // смотрим следующую свечу по умолчанию
            OffsetPercent = 0.5m;   // зазор 0.5 %
            ForceShiftPercent = 0m; // безусловный перенос выключен

            // Внешний вид
            UpperColor = Colors.Red;
            LowerColor = Colors.LimeGreen;
            MarkerColor = Colors.Yellow;
            MarkerRadius = 3;
            ShowEffortMarker = true;
        }

        #endregion

        #region Execute

        protected override void Execute()
        {
            // Вся логика реализована в Render.
        }

        #endregion

        #region Render

        public override void Render(DxVisualQueue visual)
        {
            if (Canvas == null || DataProvider == null || DataProvider.Count == 0)
                return;

            // Обновляем кисти/перьевые объекты
            if (_upperBrush == null || _upperPen == null)
            {
                _upperBrush = new XBrush(UpperColor);
                _upperPen = new XPen(_upperBrush, 1);
            }

            if (_lowerBrush == null || _lowerPen == null)
            {
                _lowerBrush = new XBrush(LowerColor);
                _lowerPen = new XPen(_lowerBrush, 1);
            }

            if (_markerBrush == null || _markerPen == null)
            {
                _markerBrush = new XBrush(MarkerColor);
                _markerPen = new XPen(_markerBrush, 1);
            }

            // Сбрасываем состояние перед полным пересчётом
            _isActive = false;
            _isWaiting = false;
            _breakoutIndex = -1;
            _breakoutDir = 0;
            _haveLastPoint = false;

            decimal kOffset = OffsetPercent / 100m;

            // Полный проход по истории
            for (int index = 0; index < DataProvider.Count; index++)
            {
                var cluster = DataProvider.GetCluster(index);
                if (cluster == null)
                    continue;

                // --- 1. Расчёт объёма / дельты / дисбаланса ---

                decimal vol = cluster.Volume;
                decimal delta = Math.Abs(cluster.Delta);
                decimal total = cluster.Bid + cluster.Ask;

                decimal imbalance = 0m;
                if (total > 0)
                    imbalance = Math.Abs(cluster.Ask - cluster.Bid) / total * 100m;

                bool isEffort =
                    vol >= MinVolume &&
                    delta >= MinDelta &&
                    imbalance >= MinImbalance;

                // --- 2. Отладочный маркер триггерной свечи ---

                if (ShowEffortMarker && isEffort)
                {
                    double mx = Canvas.GetX(index);
                    double my = GetY((double)cluster.High) - MarkerRadius * 2;
                    int r = MarkerRadius;

                    visual.FillEllipse(_markerBrush, new Point(mx, my), r, r);
                    visual.DrawEllipse(_markerPen, new Point(mx, my), r, r);
                }

                // --- 3. Старт коридора по первой свече-усилию ---

                if (!_isActive && isEffort)
                {
                    _isActive = true;
                    _isWaiting = false;
                    _breakoutIndex = -1;
                    _breakoutDir = 0;

                    _corrTop = cluster.High;
                    _corrBottom = cluster.Low;

                    _haveLastPoint = false;
                    // отрисовку начнём со следующего бара
                    continue;
                }

                // Если коридора нет — ничего не рисуем
                if (!_isActive)
                    continue;

                // --- 4. Порог пробоя с учётом зазора ---

                decimal topBreak = _corrTop;
                decimal bottomBreak = _corrBottom;

                if (OffsetPercent > 0m)
                {
                    topBreak = _corrTop * (1m + kOffset);
                    bottomBreak = _corrBottom * (1m - kOffset);
                }

                // --- 5. Логика состояний ---

                if (!_isWaiting)
                {
                    // Состояние NORMAL: коридор активен, пробоя пока нет

                    if (isEffort)
                    {
                        bool breakoutUp = cluster.High > topBreak;
                        bool breakoutDown = cluster.Low < bottomBreak;

                        if (breakoutUp || breakoutDown)
                        {
                            // Это свеча ПРОБОЯ текущего коридора

                            // Расстояние закрытия свечи пробоя от исходного коридора (в %)
                            decimal close = cluster.Close;
                            decimal distPercent = 0m;

                            if (breakoutUp)
                            {
                                if (_corrTop != 0m)
                                    distPercent = (close - _corrTop) / _corrTop * 100m;
                            }
                            else // breakoutDown
                            {
                                if (_corrBottom != 0m)
                                    distPercent = (_corrBottom - close) / _corrBottom * 100m;
                            }

                            distPercent = Math.Abs(distPercent);

                            bool useForceShift =
                                ForceShiftPercent > 0m &&
                                distPercent >= ForceShiftPercent;

                            if (useForceShift)
                            {
                                // Сильный выход: безусловный перенос коридора на эту свечу.
                                // Старый коридор считаем завершённым,
                                // новый стартует на текущей свече с новыми границами.

                                _isActive = true;
                                _isWaiting = false;
                                _breakoutIndex = -1;
                                _breakoutDir = 0;

                                _corrTop = cluster.High;
                                _corrBottom = cluster.Low;

                                // Разрываем линию: новый коридор начнётся с этой точки,
                                // но рисовать начнём со следующего бара.
                                _haveLastPoint = false;
                                continue;
                            }
                            else
                            {
                                // Обычный пробой: запускаем режим ожидания подтверждения

                                // Дорисовываем линию до свечи пробоя
                                double xBreak = Canvas.GetX(index);
                                double yTopBreak = GetY((double)_corrTop);
                                double yBotBreak = GetY((double)_corrBottom);

                                if (_haveLastPoint)
                                {
                                    visual.DrawLine(_upperPen, new Point(_lastX, _lastYTop),
                                        new Point(xBreak, yTopBreak));
                                    visual.DrawLine(_lowerPen, new Point(_lastX, _lastYBottom),
                                        new Point(xBreak, yBotBreak));
                                }

                                _lastX = xBreak;
                                _lastYTop = yTopBreak;
                                _lastYBottom = yBotBreak;
                                _haveLastPoint = true;

                                _isWaiting = true;
                                _breakoutIndex = index;
                                _breakoutDir = breakoutUp ? +1 : -1;

                                // Пока не будет подтверждения, коридор не рисуем дальше
                                continue;
                            }
                        }
                    }

                    // Если пробоя не было — обычное сопровождение коридора (отрисовка в конце цикла)
                }
                else
                {
                    // Состояние WAIT: ждём ConfirmBars свечей после пробоя
                    int barsSinceBreakout = index - _breakoutIndex;

                    if (barsSinceBreakout == ConfirmBars)
                    {
                        decimal close = cluster.Close;

                        bool returnedInside =
                            (_breakoutDir > 0 && close <= _corrTop) ||
                            (_breakoutDir < 0 && close >= _corrBottom);

                        if (returnedInside)
                        {
                            // Ложный пробой: возврат в коридор
                            // Дорисовываем линию от пробоя до текущей свечи подтверждения
                            double xConfirm = Canvas.GetX(index);
                            double yTop = GetY((double)_corrTop);
                            double yBottom = GetY((double)_corrBottom);

                            if (_haveLastPoint)
                            {
                                visual.DrawLine(_upperPen, new Point(_lastX, _lastYTop),
                                    new Point(xConfirm, yTop));
                                visual.DrawLine(_lowerPen, new Point(_lastX, _lastYBottom),
                                    new Point(xConfirm, yBottom));
                            }

                            _lastX = xConfirm;
                            _lastYTop = yTop;
                            _lastYBottom = yBottom;
                            _haveLastPoint = true;

                            _isWaiting = false;
                            _breakoutIndex = -1;
                            _breakoutDir = 0;

                            // После подтверждённого возврата ниже пойдёт обычное сопровождение
                            // (отрисовка в конце цикла)
                        }
                        else
                        {
                            // Истинный пробой:
                            // коридор считается завершённым на свече пробоя.
                            // Линия уже доведена до точки пробоя, дальше ничего не рисуем.

                            _isActive = false;
                            _isWaiting = false;
                            _breakoutIndex = -1;
                            _breakoutDir = 0;
                            _haveLastPoint = false;

                            // Переходим к поиску нового коридора
                            continue;
                        }
                    }
                    else if (barsSinceBreakout < ConfirmBars)
                    {
                        // Всё ещё ждём подтверждения, коридор не рисуем
                        continue;
                    }
                    // Если barsSinceBreakout > ConfirmBars — просто вывалимся в обычную отрисовку.
                }

                // --- 6. Обычная отрисовка коридора (активен и не в ожидании) ---

                if (_isActive && !_isWaiting)
                {
                    double x = Canvas.GetX(index);
                    double yTop = GetY((double)_corrTop);
                    double yBottom = GetY((double)_corrBottom);

                    if (_haveLastPoint)
                    {
                        visual.DrawLine(_upperPen, new Point(_lastX, _lastYTop), new Point(x, yTop));
                        visual.DrawLine(_lowerPen, new Point(_lastX, _lastYBottom), new Point(x, yBottom));
                    }

                    _lastX = x;
                    _lastYTop = yTop;
                    _lastYBottom = yBottom;
                    _haveLastPoint = true;
                }
            }
        }

        #endregion

        #region GetValues

        /// <summary>
        /// Индикатор чисто графический — значения в панели не отображаем.
        /// </summary>
        public override List<IndicatorValueInfo> GetValues(int cursorPos)
        {
            return new List<IndicatorValueInfo>();
        }

        #endregion
    }
}
