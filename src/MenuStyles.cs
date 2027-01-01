using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;

namespace BssOverlay;

/// <summary>Udseendet af menuens knapper, kontakter og skydere: alt er skåret som celler i en bikage.</summary>
internal static class MenuStyles
{
    /// <summary>Farverne slås op, hver gang de bruges, så et nyt tema virker med det samme.</summary>
    public static void Apply(ResourceDictionary target)
    {
        Theme.Attach(target);
        target.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Regex.Replace(Template, "@([a-zA-Z]+)", "{DynamicResource $1}")));
    }

    private const string Template = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:a="clr-namespace:BssOverlay;assembly=Apollo">
  <Style x:Key="Focus"><Setter Property="Control.Template"><Setter.Value><ControlTemplate>
    <Rectangle Margin="-2" Stroke="White" StrokeThickness="2" StrokeDashArray="2 1.5"/></ControlTemplate></Setter.Value></Setter></Style>

  <Style x:Key="Plain" TargetType="Button">
    <Setter Property="Foreground" Value="@keyink"/><Setter Property="TextElement.Foreground" Value="@keyink"/><Setter Property="FontWeight" Value="Bold"/><Setter Property="FontSize" Value="14"/><Setter Property="Padding" Value="20,7,20,5"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
      <a:Cut x:Name="b" Shape="Ends" Depth="10" Background="@key" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="@keyhover"/></Trigger>
        <Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.75"/></Trigger>
        <Trigger Property="IsEnabled" Value="False"><Setter TargetName="b" Property="Opacity" Value="0.4"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Big" TargetType="Button">
    <Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
      <a:Cut x:Name="b" Depth="16" Background="{TemplateBinding Background}" BorderBrush="@key" BorderThickness="2" Padding="18,12,14,10"><ContentPresenter/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
        <Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.8"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="HiveCell" TargetType="Button">
    <Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
      <a:Cut x:Name="b" Shape="Cell" Background="{TemplateBinding Background}" BorderBrush="@line" BorderThickness="3"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsDefault" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="@key"/></Trigger>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
        <Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.8"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Caption" TargetType="Button">
    <Setter Property="Foreground" Value="@text"/><Setter Property="Width" Value="28"/><Setter Property="Height" Value="32"/><Setter Property="Margin" Value="4,0,0,0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
      <a:Cut x:Name="b" Shape="Cell" Background="@board" BorderBrush="@line" BorderThickness="1.5"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Nav" TargetType="RadioButton">
    <Setter Property="TextElement.Foreground" Value="@ink"/><Setter Property="FontWeight" Value="Bold"/><Setter Property="FontSize" Value="15.5"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="RadioButton">
      <a:Cut x:Name="b" Shape="Round" Depth="7" Background="@card" Padding="16,6,16,4"><ContentPresenter x:Name="c" Opacity="0.8"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="@hover"/><Setter TargetName="c" Property="Opacity" Value="1"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter Property="TextElement.Foreground" Value="@keyink"/><Setter TargetName="b" Property="Background" Value="@key"/><Setter TargetName="c" Property="Opacity" Value="1"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Dock" TargetType="ToggleButton">
    <Setter Property="TextElement.Foreground" Value="@ink"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ToggleButton">
      <a:Cut x:Name="b" Shape="Cell" Background="@card" BorderBrush="@line" BorderThickness="2"><ContentPresenter x:Name="c" HorizontalAlignment="Center" VerticalAlignment="Center"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter Property="TextElement.Foreground" Value="@keyink"/><Setter TargetName="b" Property="Background" Value="@key"/><Setter TargetName="b" Property="BorderBrush" Value="@keyedge"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="DockTab" TargetType="ToggleButton">
    <Setter Property="TextElement.Foreground" Value="@ink"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ToggleButton">
      <a:Cut x:Name="b" Shape="Round" Depth="8" Background="@card"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="@hover"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter Property="TextElement.Foreground" Value="@keyink"/><Setter TargetName="b" Property="Background" Value="@key"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Door" TargetType="Button">
    <Setter Property="TextElement.Foreground" Value="@ink"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
      <a:Cut x:Name="b" Shape="Cell" Background="@card" BorderBrush="@line" BorderThickness="2.5"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="Tag" Value="on"><Setter Property="TextElement.Foreground" Value="@keyink"/><Setter TargetName="b" Property="Background" Value="@key"/><Setter TargetName="b" Property="BorderBrush" Value="@keyedge"/></Trigger>
        <Trigger Property="Tag" Value="tool"><Setter TargetName="b" Property="BorderBrush" Value="@key"/></Trigger>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
        <Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.8"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Small" TargetType="ToggleButton">
    <Setter Property="Foreground" Value="@ink"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ToggleButton">
      <a:Cut x:Name="b" Shape="Ends" Depth="8" Width="54" Height="25" Background="@card" BorderBrush="@ink" BorderThickness="1.5"><TextBlock x:Name="w" Text="OFF" FontSize="12.5" FontWeight="Black" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="0,3,0,0"/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsChecked" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="@keyedge"/><Setter TargetName="w" Property="Text" Value="ON"/></Trigger>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Mini" TargetType="ToggleButton">
    <Setter Property="Foreground" Value="@ink"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ToggleButton">
      <StackPanel Orientation="Horizontal" Background="Transparent"><ContentPresenter x:Name="c" VerticalAlignment="Center" Margin="0,3,8,0"/>
        <a:Cut x:Name="b" Shape="Ends" Depth="9" Width="54" Height="26" Background="@board" BorderBrush="@ink" BorderThickness="1.5"><TextBlock x:Name="w" Text="OFF" FontSize="12.5" FontWeight="Black" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="0,3,0,0"/></a:Cut></StackPanel>
      <ControlTemplate.Triggers>
        <Trigger Property="Content" Value="{x:Null}"><Setter TargetName="c" Property="Visibility" Value="Collapsed"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter TargetName="b" Property="Background" Value="@key"/><Setter TargetName="b" Property="BorderBrush" Value="@keyedge"/><Setter TargetName="w" Property="Text" Value="ON"/><Setter TargetName="w" Property="Foreground" Value="@keyink"/></Trigger>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Pick" TargetType="ToggleButton">
    <Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ToggleButton">
      <a:Cut x:Name="b" Depth="7" Background="@card" BorderBrush="Transparent" BorderThickness="1.5" Padding="7,4,4,4"><Grid><ContentPresenter x:Name="c" Opacity="0.5"/><a:Cut x:Name="m" Shape="Cell" Width="14" Height="16" Background="@key" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,4,0" Visibility="Hidden"/></Grid></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="@hover"/><Setter TargetName="c" Property="Opacity" Value="0.85"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter TargetName="b" Property="Background" Value="@hover"/><Setter TargetName="b" Property="BorderBrush" Value="@key"/><Setter TargetName="m" Property="Visibility" Value="Visible"/><Setter TargetName="c" Property="Opacity" Value="1"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Choice" TargetType="RadioButton">
    <Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="RadioButton">
      <a:Cut x:Name="b" Depth="7" Background="@card" BorderBrush="Transparent" BorderThickness="1.5" Padding="9,6,6,4"><ContentPresenter/></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="@hover"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter TargetName="b" Property="Background" Value="@hover"/><Setter TargetName="b" Property="BorderBrush" Value="@key"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Switch" TargetType="CheckBox">
    <Setter Property="Foreground" Value="@ink"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox">
      <a:Cut x:Name="b" Depth="8" Background="@card" Height="34" Padding="14,0,12,0"><DockPanel><StackPanel DockPanel.Dock="Right" Orientation="Horizontal"><TextBlock x:Name="w" Text="OFF" FontSize="13" FontWeight="Black" VerticalAlignment="Center" Margin="0,3,8,0" Opacity="0.6"/><a:Cut x:Name="k" Shape="Cell" Width="18" Height="20" Background="Transparent" BorderBrush="@ink" BorderThickness="2" Opacity="0.55" VerticalAlignment="Center"/></StackPanel><ContentPresenter x:Name="c" VerticalAlignment="Center" Margin="0,3,0,0" Opacity="0.7"/></DockPanel></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="@hover"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter TargetName="k" Property="Background" Value="@key"/><Setter TargetName="k" Property="BorderBrush" Value="@keyedge"/><Setter TargetName="k" Property="Opacity" Value="1"/><Setter TargetName="w" Property="Text" Value="ON"/><Setter TargetName="w" Property="Opacity" Value="1"/><Setter TargetName="c" Property="Opacity" Value="1"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Power" TargetType="CheckBox">
    <Setter Property="Foreground" Value="@ink"/><Setter Property="VerticalAlignment" Value="Center"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox">
      <a:Cut x:Name="b" Shape="Ends" Depth="11" Background="@card" BorderBrush="@line" BorderThickness="1.5" Height="32" Padding="18,0,16,0"><StackPanel Orientation="Horizontal"><ContentPresenter x:Name="c" VerticalAlignment="Center" Margin="0,3,10,0" Opacity="0.8"/><TextBlock x:Name="w" Text="OFF" FontSize="14" FontWeight="Black" VerticalAlignment="Center" Margin="0,3,8,0" Opacity="0.6"/><a:Cut x:Name="k" Shape="Cell" Width="18" Height="20" Background="Transparent" BorderBrush="@ink" BorderThickness="2" Opacity="0.55" VerticalAlignment="Center"/></StackPanel></a:Cut>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger>
        <Trigger Property="IsChecked" Value="True"><Setter TargetName="k" Property="Background" Value="@key"/><Setter TargetName="k" Property="BorderBrush" Value="@keyedge"/><Setter TargetName="k" Property="Opacity" Value="1"/><Setter TargetName="w" Property="Text" Value="ON"/><Setter TargetName="w" Property="Opacity" Value="1"/><Setter TargetName="b" Property="BorderBrush" Value="@key"/><Setter TargetName="c" Property="Opacity" Value="1"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Slide" TargetType="Slider">
    <Setter Property="Cursor" Value="SizeWE"/><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Slider">
      <a:Cut Depth="8" Background="@card" Height="32"><a:Cut x:Name="PART_Fill" Depth="8" Background="@fill" HorizontalAlignment="Left"/></a:Cut>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Field" TargetType="TextBox">
    <Setter Property="Foreground" Value="#16222B"/><Setter Property="Background" Value="White"/><Setter Property="BorderBrush" Value="@line"/><Setter Property="BorderThickness" Value="2"/>
    <Setter Property="Padding" Value="6,5,6,2"/><Setter Property="FontWeight" Value="Bold"/>
  </Style>

  <Style TargetType="ScrollBar">
    <Setter Property="Width" Value="10"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
      <Track x:Name="PART_Track" IsDirectionReversed="True"><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="@key" Opacity="0.7" Margin="3,0,1,0"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>
""";
}
