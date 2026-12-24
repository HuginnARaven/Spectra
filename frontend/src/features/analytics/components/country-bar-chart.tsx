import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Bar, BarChart, XAxis, CartesianGrid, LabelList } from "recharts";
import { ChartContainer, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart.tsx";
import {useAppSelector} from "@/app/hooks.ts";
import { useMemo } from "react";

const chartData = [
    { country: "USA", visits: 1200 },
    { country: "Ukraine", visits: 900 },
    { country: "Germany", visits: 400 },
    { country: "Poland", visits: 300 },
    { country: "France", visits: 200 },
];


const chartConfig = {
    visits: {
        label: "Url Visits",
        color: "var(--primary)",
    },
    label: {
        color: "var(--background)",
    },
} satisfies ChartConfig


export function CountryBarChart() {
    const { topCountries } = useAppSelector((state) => state.analytics.urlAnalyticsData);

    const { barsData, totalOtherVisits } = useMemo(() => {
        const rawData = topCountries.length > 0 ? topCountries : chartData;

        const namedCountries = rawData.filter((item) => item.country !== "Other");
        const existingOtherVisits = rawData
            .filter((item) => item.country === "Other")
            .reduce((sum, item) => sum + item.visits, 0);

        const top5 = namedCountries.slice(0, 5);
        const overflowVisits = namedCountries
            .slice(5)
            .reduce((sum, item) => sum + item.visits, 0);

        return {
            barsData: top5,
            totalOtherVisits: existingOtherVisits + overflowVisits,
        };
    }, [topCountries]);
    
    return (
        <Card className="flex flex-col h-full">
            <CardHeader>
                <CardTitle>Visits by Country</CardTitle>
                <CardDescription>Top 5 countries performing well</CardDescription>
                {totalOtherVisits > 0 && (
                    <CardAction className="text-xs text-muted-foreground tabular-nums whitespace-nowrap">
                        Other: <span className="font-medium text-foreground">{totalOtherVisits.toLocaleString()}</span>
                    </CardAction>
                )}
            </CardHeader>
            <CardContent className="flex-1 min-h-0 w-full pb-2">
                <div className="relative w-full h-full">
                    {barsData.length > 0 ? (
                        <ChartContainer config={chartConfig} className="absolute inset-0 w-full h-full">
                            <BarChart
                                accessibilityLayer
                                data={barsData}
                                margin={{
                                    top: 30,
                                }}
                            >
                                <CartesianGrid vertical={false} />
                                <XAxis
                                    dataKey="country"
                                    tickLine={false}
                                    axisLine={false}
                                    tickMargin={10}
                                    minTickGap={32}
                                    interval={0}
                                    tickFormatter={(value) => {
                                        return value.length > 10 ? `${value.substring(0, 10)}...` : value;
                                    }}
                                />
                                <ChartTooltip
                                    cursor={false}
                                    content={<ChartTooltipContent hideLabel />}
                                />
                                <Bar dataKey="visits" fill="var(--color-visits)" radius={8} maxBarSize={150}>
                                    <LabelList
                                        position="top"
                                        offset={12}
                                        className="fill-foreground"
                                        fontSize={12}
                                    />
                                </Bar>
                            </BarChart>
                        </ChartContainer>
                    ) : (
                        <div className="flex h-full flex-col items-center justify-center gap-1 text-center text-muted-foreground">
                            <span className="text-2xl font-semibold text-foreground tabular-nums">
                                {totalOtherVisits.toLocaleString()}
                            </span>
                            <span className="text-xs">Visits from other countries</span>
                        </div>
                    )}
                </div>
            </CardContent>
        </Card>
    );
}