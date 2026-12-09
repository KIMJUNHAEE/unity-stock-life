extends Control
var main
var chart_config={}
var drag_accum=0.0
func _ready(): mouse_filter=Control.MOUSE_FILTER_PASS
func _draw():
	if main!=null: main.draw_chart(self)
func _process(_delta):
	if is_visible_in_tree(): queue_redraw()
func _gui_input(event):
	if main!=null: main.chart_input(self,event)
